using System.Text.Json;
using Bup.Analytics.Core;

if (args.Length != 2) return 2;
try
{
    var config = JsonSerializer.Deserialize<QueueConnection>(File.ReadAllText(args[0]), ObservationFiles.Json)!;
    using var store = new QueueStore(config);
    Require((await store.List()).Count == 0, "Test workspace must start empty.");
    Guid id = Guid.NewGuid();
    var settings = new DrivingExperimentSettings { same_direction_cars = 2, oncoming_cars = 3, traffic_speed_kmh = 25, speed_limit_kmh = 45 };
    var create = new { id, first_name = "BUP", last_name = "Synthetic Connection Test", configuration = settings };
    await store.Call<JsonElement>("create", create);
    await store.Call<JsonElement>("create", create);
    var rows = await store.List();
    Require(rows.Count == 1 && rows[0].id == id && rows[0].status == "bekliyor", "Create/retry did not produce one waiting record.");
    Guid token = Guid.NewGuid();
    var claim = await store.Call<JsonElement>("claim", new { claim_token = token });
    Require(claim.GetProperty("id").GetGuid() == id && claim.GetProperty("status").GetString() == "oynaniyor", "Game claim failed.");
    var other = await store.Call<JsonElement>("claim", new { claim_token = Guid.NewGuid() });
    Require(!other.TryGetProperty("id", out _), "Second game claimed the same record.");
    var retry = await store.Call<JsonElement>("claim", new { claim_token = token });
    Require(retry.GetProperty("id").GetGuid() == id, "Claim retry lost its record.");
    var result = new ObservationSession { session_id = id.ToString(), participant_code = claim.GetProperty("participant_code").GetString()!,
        started_utc = DateTime.UtcNow.ToString("O"), ended_utc = DateTime.UtcNow.ToString("O"), status = "completed", end_reason = "Synthetic HTTPS integration test only", duration_s = 2, speed_limit_kmh = 45 };
    for (int i = 0; i < 3; i++) result.samples.Add(new ObservationSample { time_s = i, speed_kmh = 20, phase = "test", blinker = "None" });
    result.events.Add(new ObservationEvent { scenario_id = 1, title = "Synthetic test", passed = true, reason = "Synthetic result only" });
    ObservationFiles.Validate(result);
    await store.Call<JsonElement>("finish", new { id, claim_token = token, result });
    await store.Call<JsonElement>("finish", new { id, claim_token = token, result });
    var detail = await store.Detail(id);
    Require(detail.status == "tamamlandi" && detail.result?.samples.Count == 3 && detail.result.events.Count == 1, "Completed record lacks its observations.");
    rows = await store.List();
    Require(rows.Count == 1 && rows[0].sample_count == 3 && rows[0].event_count == 1 && rows[0].status == "tamamlandi", "List metadata did not refresh.");
    var invalid = new QueueConnection { supabase_url = config.supabase_url, publishable_key = config.publishable_key, workspace_key = new string('x', 43) };
    using var denied = new QueueStore(invalid);
    bool rejected = false; try { await denied.List(); } catch (InvalidOperationException) { rejected = true; }
    Require(rejected, "Unknown workspace key accepted.");
    File.WriteAllText(args[1], "PASS: actual desktop QueueStore over live HTTPS; create -> waiting -> exclusive game claim -> playing -> observations + completed -> detail/list analysis data; create/claim/finish retries idempotent; unknown workspace key rejected. Synthetic isolated workspace only.");
    Console.WriteLine("PASS: live queue HTTPS integration."); return 0;
}
catch (Exception exception) { File.WriteAllText(args[1], "FAIL: " + exception.Message); Console.WriteLine("FAIL: " + exception.Message); return 1; }
static void Require(bool value, string message) { if (!value) throw new Exception(message); }
