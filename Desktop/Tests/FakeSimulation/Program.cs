using System.Text.Json;
using System.Diagnostics;

var options = new JsonSerializerOptions { IncludeFields = true };
int stationIndex = Array.IndexOf(args, "--bup-station-directory");
if (stationIndex >= 0)
{
    string directory = args[stationIndex + 1]; Directory.CreateDirectory(directory);
    File.AppendAllText(Path.Combine(directory, "process-count.txt"), "process\n");
    var accepted = new HashSet<string>();
    var until = DateTime.UtcNow.AddSeconds(40);
    using var process = Process.GetCurrentProcess();
    while (DateTime.UtcNow < until)
    {
        string command = Path.Combine(directory, "command.json");
        if (File.Exists(command))
        {
            var value = JsonSerializer.Deserialize<RemoteLaunchRequest>(File.ReadAllText(command), options)!;
            if (accepted.Add(value.session_id)) Simulate(value);
        }
        string target = Path.Combine(directory, "game.json");
        File.WriteAllText(target + ".tmp", JsonSerializer.Serialize(new { process_id = process.Id, process_started_ticks = process.StartTime.ToUniversalTime().Ticks,
            updated_utc = DateTimeOffset.UtcNow, state = "waiting", session_id = "", error = "" }));
        File.Move(target + ".tmp", target, true);
        Thread.Sleep(30);
    }
    return 0;
}
int index = Array.IndexOf(args, "--bup-session-file");
if (index < 0 || index + 1 >= args.Length) return 2;
Simulate(JsonSerializer.Deserialize<RemoteLaunchRequest>(File.ReadAllText(args[index + 1]), options)!);
return 0;

void Simulate(RemoteLaunchRequest request)
{
Directory.CreateDirectory(request.output_directory);
File.AppendAllText(Path.Combine(request.output_directory, "test-launch-count.txt"), "launch\n");
var document = new ObservationSession { session_id = request.session_id, participant_code = request.participant_code,
    started_utc = DateTime.UtcNow.ToString("O"), ended_utc = DateTime.UtcNow.ToString("O"), status = "completed", duration_s = 25f, speed_limit_kmh = 50f };
for (int i = 0; i < 250; i++) document.samples.Add(new ObservationSample { time_s = i * 0.1f, speed_kmh = i < 100 ? 60 : 30, phase = "Transit", blinker = "None" });
document.events.Add(new ObservationEvent { scenario_id = 1, title = "Synthetic test", passed = true, reason = "Test only" });
document.actions.Add(new ObservationAction { time_s = 5, kind = "phone_opened", detail = "Test only" });
string target = Path.Combine(request.output_directory, request.session_id + ".ready.json");
File.WriteAllText(target + ".tmp", JsonSerializer.Serialize(document, options));
File.Move(target + ".tmp", target);
}
