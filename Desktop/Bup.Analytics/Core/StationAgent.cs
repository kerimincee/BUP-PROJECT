using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace Bup.Analytics.Core;

public sealed class AgentJournal
{
    public Guid claim_token { get; set; } = Guid.NewGuid();
    public ExperimentRun? run { get; set; }
    public int? process_id { get; set; }
    public long process_started_ticks { get; set; }
    public string phase { get; set; } = "idle";
    public bool running_reported { get; set; }
    public int sample_count { get; set; }
    public int event_count { get; set; }
    public int action_count { get; set; }
    public int? game_process_id { get; set; }
    public long game_started_ticks { get; set; }
    public bool game_starting { get; set; }
    public DateTimeOffset? launch_sent_at { get; set; }
}

public sealed class BuildCapabilities
{
    public int protocol_version { get; set; }
    public string build_version { get; set; } = "";
    public string[] scenarios { get; set; } = [];
}

/// <summary>Single-user station listener. No shell commands arrive from the cloud.</summary>
public sealed partial class StationAgent : IDisposable
{
    readonly SupabaseStore store;
    readonly Guid stationId;
    readonly string executable, journalPath, outboxRoot;
    readonly Mutex stationMutex;
    readonly BuildCapabilities capabilities;
    AgentJournal state;
    public bool HasActiveRun => state.run != null;
    public string Description { get; private set; } = "Komut bekleniyor.";

    public StationAgent(SupabaseStore store, Guid stationId, string executable, string? stateRoot = null, string? outboxRoot = null)
    {
        this.store = store; this.stationId = stationId;
        this.outboxRoot = outboxRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BUP", "Station", "Outbox");
        this.executable = Path.GetFullPath(executable);
        if (!File.Exists(this.executable) || Path.GetExtension(this.executable).ToLowerInvariant() != ".exe")
            throw new InvalidOperationException("Kurulu Unity .exe dosyasını seç.");
        string capabilityPath = Path.Combine(Path.GetDirectoryName(this.executable)!, "bup-capabilities.json");
        if (!File.Exists(capabilityPath) || new FileInfo(capabilityPath).Length > 16384)
            throw new InvalidOperationException("Bu build uzaktan başlatmayı desteklemiyor. Unity'den güncel Windows build'i al; yanında bup-capabilities.json bulunmalı.");
        capabilities = JsonSerializer.Deserialize<BuildCapabilities>(File.ReadAllText(capabilityPath), ObservationFiles.Json)!;
        if (capabilities == null || capabilities.protocol_version is not (1 or 2) || !capabilities.scenarios.Contains("five_event_city_v1"))
            throw new InvalidOperationException("Desteklenmeyen oyun protokolü.");
        stationMutex = new Mutex(false, "Local\\BUP-Station-" + stationId);
        try { if (!stationMutex.WaitOne(0)) { stationMutex.Dispose(); throw new InvalidOperationException("Bu istasyonda başlatıcı zaten çalışıyor."); } }
        catch (AbandonedMutexException) { /* Prior agent crashed; durable journal remains authoritative. */ }
        journalPath = Path.Combine(stateRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BUP", "Station", "State"),
            store.ProjectFingerprint, store.UserId, stationId + ".json");
        try
        {
            state = File.Exists(journalPath) ? JsonSerializer.Deserialize<AgentJournal>(File.ReadAllText(journalPath), ObservationFiles.Json)! : new();
            if (state == null) throw new InvalidDataException("Başlatıcı günlüğü boş.");
            Save();
        }
        catch { stationMutex.ReleaseMutex(); stationMutex.Dispose(); throw new InvalidDataException("Başlatıcı günlüğü okunamadı. Yeniden başlatmadan önce aktif oyunu kontrol et."); }
    }

    string Outbox(Guid id) => Path.Combine(outboxRoot, id.ToString());
    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        string temporary = journalPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(state, ObservationFiles.Json));
        File.Move(temporary, journalPath, true);
    }

    public async Task Tick()
    {
        if (capabilities.protocol_version == 2 && state.run == null && !EnsureWaitingGame()) return;
        await store.Rpc<string>("station_heartbeat", new { p_station_id = stationId, p_build_version = capabilities.build_version, p_scenarios = capabilities.scenarios });
        if (state.run == null)
        {
            var commands = await store.Rpc<List<StationCommand>>("claim_station_command", new { p_station_id = stationId, p_claim_token = state.claim_token });
            if (commands.Count == 0) { Description = "Çevrimiçi • Başlatma komutu bekleniyor."; return; }
            var command = commands[0];
            if (command.kind != "launch" || command.expires_at <= DateTimeOffset.UtcNow) throw new InvalidOperationException("Komutun süresi dolmuş veya komut desteklenmiyor.");
            var runs = await store.Request<List<ExperimentRun>>(HttpMethod.Get, "rest/v1/experiment_sessions?id=eq." + command.session_id + "&select=*");
            if (runs.Count != 1 || runs[0].station_id != stationId || !capabilities.scenarios.Contains(runs[0].scenario_key))
                throw new InvalidOperationException("İstasyona ait desteklenen oturum bulunamadı.");
            state.run = runs[0]; state.phase = "claimed"; Save();
        }
        if (state.phase == "claimed") Launch();
        if (capabilities.protocol_version == 2 && !state.running_reported) DeliverPersistentCommand();
        await Transfer();
    }

    void Launch()
    {
        var run = state.run!;
        string directory = Outbox(run.id);
        Directory.CreateDirectory(directory);
        string marker = Path.Combine(directory, "launch-started.json");
        if (File.Exists(marker))
        {
            if (capabilities.protocol_version == 2)
            {
                state.process_id = state.game_process_id; state.process_started_ticks = state.game_started_ticks;
                state.launch_sent_at ??= DateTimeOffset.UtcNow; state.phase = "launched"; Save(); return;
            }
            // Never start a second process to resolve an ambiguous crash window.
            state.phase = "starting"; Save(); return;
        }
        var launch = new RemoteLaunchRequest { session_id = run.id.ToString(), participant_code = run.participant_code,
            scenario_key = run.scenario_key, configuration = run.configuration, output_directory = directory };
        string requestPath = Path.Combine(directory, "launch.json");
        File.WriteAllText(requestPath, JsonSerializer.Serialize(launch, ObservationFiles.Json));
        using (var file = new FileStream(marker, FileMode.CreateNew, FileAccess.Write))
        using (var writer = new StreamWriter(file)) writer.Write(JsonSerializer.Serialize(new { run.id, started_utc = DateTimeOffset.UtcNow }));
        state.phase = "starting"; Save();
        if (capabilities.protocol_version == 2)
        {
            state.process_id = state.game_process_id;
            state.process_started_ticks = state.game_started_ticks;
            state.launch_sent_at = DateTimeOffset.UtcNow;
            // Journal precedes delivery: recovery never sends this session twice.
            state.phase = "launched"; Save();
            return;
        }
        try
        {
            var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable)! };
            info.ArgumentList.Add("--bup-session-file"); info.ArgumentList.Add(requestPath);
            info.ArgumentList.Add("-logFile"); info.ArgumentList.Add(Path.Combine(directory, "Unity.log"));
            // Only the participant's simulation is interactive; no password/token is passed.
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Oyun prosesi oluşturulamadı.");
            state.process_id = process.Id; state.process_started_ticks = process.StartTime.ToUniversalTime().Ticks;
            state.phase = "launched"; Save();
        }
        catch { state.phase = "launch_failed"; Save(); throw; }
    }

    async Task Transfer()
    {
        var run = state.run!;
        if (state.phase == "launch_failed")
        {
            await Report("failed", "pending", "Windows oyunu başlatamadı. Exe ve kurulum kontrol edilmeli.");
            Finish(); return;
        }
        string directory = Outbox(run.id);
        string ready = Path.Combine(directory, run.id + ".ready.json");
        string partial = Path.Combine(directory, run.id + ".partial.json");
        bool final = File.Exists(ready);
        string path = final ? ready : partial;
        if (!File.Exists(path))
        {
            if (capabilities.protocol_version == 2 && state.launch_sent_at.HasValue && DateTimeOffset.UtcNow - state.launch_sent_at.Value > TimeSpan.FromSeconds(90))
            {
                // Do not free the station: a delayed scene could still start. User must close the game.
                Description = "Oyun 90 saniyede sürüşü onaylamadı. Oyun ekranını kontrol et; iptal etmek için oyunu kapat.";
                if (state.process_id.HasValue && !ProcessIsRunning()) { await Report("failed", "pending", "Oyun başlatmayı onaylamadan kapandı."); Finish(); }
                return;
            }
            if (state.process_id.HasValue && !ProcessIsRunning())
            {
                await Report("failed", "pending", "Oyun ölçüm başlatmadan kapandı."); Finish(); return;
            }
            Description = state.process_id.HasValue ? "Oyun açılıyor; sürücü ve sahne hazır bilgisi bekleniyor."
                : "Başlatma onayı belirsiz. İkinci oyun açılmadı; oyun bilgisayarında kontrol gerekli.";
            return;
        }
        var document = ObservationFiles.Read(path);
        if (document.session_id != run.id.ToString() || document.participant_code != run.participant_code)
            throw new InvalidDataException("Kayıt ve uzak oturum kimlikleri uyuşmuyor.");
        if (!state.running_reported)
        {
            await Report("running", "syncing", null);
            state.running_reported = true; Save();
        }
        // Stable full chunks make retries independent of checkpoint timing.
        int available = final ? document.samples.Count : document.samples.Count / 100 * 100;
        while (state.sample_count < available)
        {
            var chunk = document.samples.Skip(state.sample_count).Take(Math.Min(100, available - state.sample_count)).ToArray();
            await store.Request<string>(HttpMethod.Post, "rest/v1/telemetry_batches?on_conflict=session_id,sequence",
                new { session_id = run.id, owner_id = run.owner_id, sequence = state.sample_count / 100, samples = chunk }, "resolution=ignore-duplicates,return=minimal");
            state.sample_count += chunk.Length; Save();
        }
        while (state.event_count < document.events.Count)
        {
            var item = document.events[state.event_count];
            await store.Request<string>(HttpMethod.Post, "rest/v1/event_results?on_conflict=session_id,sequence",
                new { session_id = run.id, owner_id = run.owner_id, sequence = state.event_count * 2, scenario_id = item.scenario_id, result = item }, "resolution=ignore-duplicates,return=minimal");
            state.event_count++; Save();
        }
        while (state.action_count < document.actions.Count)
        {
            await store.Request<string>(HttpMethod.Post, "rest/v1/event_results?on_conflict=session_id,sequence",
                new { session_id = run.id, owner_id = run.owner_id, sequence = state.action_count * 2 + 1, scenario_id = 0,
                    result = new { record_kind = "action", action = document.actions[state.action_count] } }, "resolution=ignore-duplicates,return=minimal");
            state.action_count++; Save();
        }
        Description = $"{run.participant_code} • {state.sample_count} ölçüm / {state.event_count} olay aktarıldı.";
        if (final)
        {
            string status = document.status == "completed" ? "completed" : document.status == "interrupted" ? "interrupted" : "failed";
            await Report(status, "complete", document.end_reason);
            Finish();
        }
        else if (state.process_id.HasValue && !ProcessIsRunning())
        {
            // A crash may leave a partial file. Flush its tail, preserving an explicit interruption.
            document.status = "interrupted"; document.end_reason = "Oyun son kontrol noktasından sonra kapandı; son 5 saniyeye kadar veri eksik olabilir.";
            document.ended_utc = DateTime.UtcNow.ToString("O");
            File.WriteAllText(ready + ".tmp", JsonSerializer.Serialize(document, ObservationFiles.Json));
            File.Move(ready + ".tmp", ready, true);
        }
    }

    bool ProcessIsRunning()
    {
        try
        {
            using var process = Process.GetProcessById(state.process_id!.Value);
            return !process.HasExited && process.StartTime.ToUniversalTime().Ticks == state.process_started_ticks;
        }
        catch (ArgumentException) { return false; }
    }
    Task<string> Report(string status, string upload, string? reason) => store.Rpc<string>("report_station_session",
        new { p_session_id = state.run!.id, p_claim_token = state.claim_token, p_status = status, p_upload_status = upload, p_reason = reason });
    void Finish() { state = new AgentJournal { game_process_id = state.game_process_id, game_started_ticks = state.game_started_ticks, game_starting = state.game_starting }; Save(); Description = "Oturum kapandı; kayıtlar korundu. Yeni komut bekleniyor."; }
    public void Dispose() { stationMutex.ReleaseMutex(); stationMutex.Dispose(); }
}
