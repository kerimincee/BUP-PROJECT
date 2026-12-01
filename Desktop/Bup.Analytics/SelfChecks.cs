using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Bup.Analytics.Core;

namespace Bup.Analytics;

internal static class SelfChecks
{
    public static void Run(string fakeExecutable, string reportPath)
    {
        string root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reportPath))!, "AgentCheck_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var fakeBuild = new BuildCapabilities { protocol_version = 2, build_version = "TEST_ONLY", scenarios = ["five_event_city_v1"] };
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(fakeExecutable))!, "bup-capabilities.json"), JsonSerializer.Serialize(fakeBuild));
        using var mock = new MockServer();
        using var store = new SupabaseStore("https://test.supabase.co", "sb_publishable_test_only", mock);
        store.SignIn("device@example.invalid", "not-a-real-password").GetAwaiter().GetResult();
        var agent = new StationAgent(store, mock.Run.station_id, fakeExecutable, Path.Combine(root, "State"), Path.Combine(root, "Outbox"));
        bool restarted = false;
        try
        {
            for (int i = 0; i < 160 && !mock.Completed; i++)
            {
                try { agent.Tick().GetAwaiter().GetResult(); }
                catch (InvalidOperationException exception) when (exception.Message.Contains("HTTP 503") && !restarted)
                {
                    // Server received the batch, but its acknowledgement was lost. Restart the agent.
                    agent.Dispose();
                    agent = new StationAgent(store, mock.Run.station_id, fakeExecutable, Path.Combine(root, "State"), Path.Combine(root, "Outbox"));
                    restarted = true;
                }
                if (!mock.Completed) Thread.Sleep(25);
            }
            Require(mock.Completed && restarted, "Agent did not recover and complete the run.");
            Require(mock.Batches.Count == 3 && mock.Batches.Values.Sum(x => x) == 250, "Batch retry duplicated or lost samples.");
            Require(mock.Results.SetEquals([0, 1]), "Scenario and action sequence namespaces collided.");
            string directory = Path.Combine(root, "Outbox", mock.Run.id.ToString());
            Require(File.ReadAllLines(Path.Combine(directory, "test-launch-count.txt")).Length == 1, "Recovery launched the game twice.");
            var document = ObservationFiles.Read(Path.Combine(directory, mock.Run.id + ".ready.json"));
            var analysis = DrivingAnalysis.From(document);
            Require(analysis.MaxSpeed == 60 && analysis.PhoneEvents == 1 && analysis.HardBrakingEpisodes == 1, "Analysis metrics are incorrect.");
            DrivingAnalysis.ExportCsv(document, Path.Combine(root, "measurements.csv"));
            Require(File.ReadAllLines(Path.Combine(root, "measurements.csv")).Length == 251, "CSV row count is incorrect.");
            document.samples[1].time_s = -1;
            bool denied = false;
            try { ObservationFiles.Validate(document); } catch (InvalidDataException) { denied = true; }
            Require(denied, "Invalid telemetry was accepted.");
            denied = false;
            try { using var bad = new SupabaseStore("https://test.supabase.co", "sb_secret_never_use"); } catch (ArgumentException) { denied = true; }
            Require(denied, "Secret key accepted by client.");
            // A second independent session must reuse the waiting process.
            var journal = JsonSerializer.Deserialize<AgentJournal>(File.ReadAllText(Path.Combine(root, "State", store.ProjectFingerprint, store.UserId, mock.Run.station_id + ".json")), ObservationFiles.Json)!;
            int gamePid = journal.game_process_id!.Value;
            mock.NextRun();
            for (int i = 0; i < 160 && !mock.Completed; i++) { agent.Tick().GetAwaiter().GetResult(); if (!mock.Completed) Thread.Sleep(25); }
            Require(mock.Completed && mock.Batches.Values.Sum() == 250, "Second session did not complete.");
            string gameDirectory = Path.Combine(root, "State", store.ProjectFingerprint, store.UserId, mock.Run.station_id + "-game");
            Require(File.ReadAllLines(Path.Combine(gameDirectory, "process-count.txt")).Length == 1, "Second session opened another game.");
            using (var process = System.Diagnostics.Process.GetProcessById(gamePid)) { Require(!process.HasExited, "Game closed instead of waiting."); process.Kill(); }
            File.WriteAllText(reportPath, "PASS: two sessions -> same persistent child process -> 250 samples each + scenario + action -> mocked Supabase -> completed; lost acknowledgement + agent restart caused no duplicate launch or samples; analysis/CSV/validation checks passed.\nFixtures: " + root);
        }
        finally { agent.Dispose(); }
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    sealed class MockServer : HttpMessageHandler
    {
        public ExperimentRun Run { get; } = new() { id = Guid.NewGuid(), station_id = Guid.NewGuid(), owner_id = Guid.NewGuid(), participant_code = "TEST_ONLY", scenario_key = "five_event_city_v1", status = "preparing", created_at = DateTimeOffset.UtcNow };
        public Dictionary<int, int> Batches { get; } = [];
        public HashSet<int> Results { get; } = [];
        public bool Completed { get; private set; }
        public void NextRun() { Run.id = Guid.NewGuid(); Batches.Clear(); Results.Clear(); Completed = false; }
        bool acknowledgementLost;
        readonly Guid device = Guid.NewGuid();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/auth/v1/token") return Reply(new { access_token = "test-jwt", refresh_token = "test-refresh", expires_in = 3600, user = new { id = device } });
            Require(request.Headers.Authorization?.Parameter == "test-jwt", "User JWT missing.");
            Require(request.Headers.GetValues("apikey").Single() == "sb_publishable_test_only", "Wrong API key header.");
            string body = request.Content == null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
            using var json = JsonDocument.Parse(body);
            var data = json.RootElement;
            if (path.EndsWith("/station_heartbeat")) return Reply("");
            if (path.EndsWith("/claim_station_command")) return Reply(new[] { new StationCommand { id = Guid.NewGuid(), session_id = Run.id, kind = "launch", expires_at = DateTimeOffset.UtcNow.AddMinutes(2) } });
            if (path == "/rest/v1/experiment_sessions") return Reply(new[] { Run });
            if (path == "/rest/v1/telemetry_batches")
            {
                Require(data.GetProperty("session_id").GetGuid() == Run.id && data.GetProperty("owner_id").GetGuid() == Run.owner_id, "Wrong run owner in upload.");
                Require(request.Headers.GetValues("Prefer").Single().Contains("ignore-duplicates"), "Retry is not idempotent.");
                int sequence = data.GetProperty("sequence").GetInt32();
                Batches.TryAdd(sequence, data.GetProperty("samples").GetArrayLength());
                if (!acknowledgementLost) { acknowledgementLost = true; return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable); }
                return Reply("");
            }
            if (path == "/rest/v1/event_results") { Results.Add(data.GetProperty("sequence").GetInt32()); return Reply(""); }
            if (path.EndsWith("/report_station_session"))
            {
                if (data.GetProperty("p_status").GetString() == "completed")
                {
                    Require(data.GetProperty("p_upload_status").GetString() == "complete", "Session ended before upload completion.");
                    Completed = true;
                }
                return Reply("");
            }
            throw new Exception("Unexpected mock endpoint: " + path);
        }
        static HttpResponseMessage Reply(object value) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value, ObservationFiles.Json), Encoding.UTF8, "application/json") };
    }
}
