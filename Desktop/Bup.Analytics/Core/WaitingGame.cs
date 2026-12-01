using System.Diagnostics;
using System.Text.Json;

namespace Bup.Analytics.Core;

public sealed partial class StationAgent
{
    string StationDirectory => Path.Combine(Path.GetDirectoryName(journalPath)!, stationId + "-game");
    void DeliverPersistentCommand()
    {
        string target = Path.Combine(StationDirectory, "command.json");
        if (File.Exists(target))
        {
            var existing = JsonSerializer.Deserialize<RemoteLaunchRequest>(File.ReadAllText(target), ObservationFiles.Json);
            if (existing?.session_id == state.run!.id.ToString()) return;
        }
        // Safe to repeat after any crash: the game keeps a durable receipt per session.
        string request = Path.Combine(Outbox(state.run!.id), "launch.json");
        File.WriteAllText(target + ".tmp", File.ReadAllText(request));
        File.Move(target + ".tmp", target, true);
    }
    sealed class GameHeartbeat
    {
        public int process_id { get; set; }
        public long process_started_ticks { get; set; }
        public DateTimeOffset updated_utc { get; set; }
        public string state { get; set; } = "";
        public string session_id { get; set; } = "";
        public string error { get; set; } = "";
    }

    bool EnsureWaitingGame()
    {
        Directory.CreateDirectory(StationDirectory);
        if (state.game_process_id.HasValue)
        {
            bool alive;
            try
            {
                using var process = Process.GetProcessById(state.game_process_id.Value);
                alive = !process.HasExited && process.StartTime.ToUniversalTime().Ticks == state.game_started_ticks;
            }
            catch (ArgumentException) { alive = false; }
            if (alive)
            {
                string path = Path.Combine(StationDirectory, "game.json");
                try
                {
                    var beat = File.Exists(path) ? JsonSerializer.Deserialize<GameHeartbeat>(File.ReadAllText(path), ObservationFiles.Json) : null;
                    if (beat != null && beat.process_id == state.game_process_id && beat.process_started_ticks == state.game_started_ticks
                        && DateTimeOffset.UtcNow - beat.updated_utc < TimeSpan.FromSeconds(5) && beat.state == "waiting" && beat.error.Length == 0)
                    { Description = "Oyun hazır • Simülasyonun başlatılması bekleniyor."; return true; }
                }
                catch (IOException) { }
                catch (JsonException) { }
                Description = "Oyun açık; bekleme ekranının hazır olması bekleniyor."; return false;
            }
            state.game_process_id = null; state.game_starting = false; Save();
        }
        if (state.game_starting)
        {
            Description = "Oyun açılışı belirsiz. İkinci oyun açılmadı; cihazda kontrol gerekli."; return false;
        }
        // Do not replay an unaccepted command after restarting an idle game.
        string command = Path.Combine(StationDirectory, "command.json");
        if (File.Exists(command)) File.Delete(command);
        state.game_starting = true; Save();
        try
        {
            var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable)! };
            info.ArgumentList.Add("--bup-station-directory"); info.ArgumentList.Add(StationDirectory);
            info.ArgumentList.Add("-logFile"); info.ArgumentList.Add(Path.Combine(StationDirectory, "Unity.log"));
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Oyun açılamadı.");
            state.game_process_id = process.Id; state.game_started_ticks = process.StartTime.ToUniversalTime().Ticks;
            state.game_starting = false; Save();
        }
        catch { state.game_starting = false; Save(); throw; }
        Description = "Oyun bekleme modunda açılıyor…"; return false;
    }
}
