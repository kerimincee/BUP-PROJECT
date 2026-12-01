using System.Text.Json;
using Bup.Analytics.Core;
using Frame = PedestrianEncounterTracker.Frame;

int checks = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
Frame F(float progress, bool green = false, bool phone = false, bool passed = false, float ttc = -1) => new() {
    delta_s = 0.5f, progress_m = progress, green = green, phone = phone, vehicle_passed = passed,
    vehicle_ttc_s = ttc, vehicle_distance_m = ttc >= 0 ? ttc * 10 : -1, vehicle_clearance_m = -1 };
var red = new PedestrianEncounterTracker(0); red.Tick(F(-1)); red.Tick(F(0)); red.Tick(F(9, true));
Check(!red.Result().passed && red.Measurement.entry_signal == "RED", "Red entry overwritten by later green");
var green = new PedestrianEncounterTracker(0); green.Tick(F(-1)); green.Tick(F(0, true)); green.Tick(F(9, true));
Check(green.Result().passed && green.Measurement.waiting_s == 0.5f, "Safe green wait failed");
var phone = new PedestrianEncounterTracker(1); phone.Tick(F(-1, phone:true)); phone.Tick(F(0, phone:true)); phone.Tick(F(3, phone:true)); phone.Tick(F(9));
Check(!phone.Result().passed && phone.Measurement.phone_crossing_s == 1, "Crossing phone interval lost");
var closedPhone = new PedestrianEncounterTracker(1); closedPhone.Tick(F(-1, phone:true)); closedPhone.Tick(F(0)); closedPhone.Tick(F(9));
Check(closedPhone.Result().passed, "Phone closed before crossing falsely penalized");
var truck = new PedestrianEncounterTracker(2); truck.Tick(F(0));
var left = F(3); left.looking_left = true; truck.Tick(left);
var right = F(3); right.looking_right = true; truck.Tick(right);
truck.Tick(F(6, passed:true)); truck.Tick(F(9, passed:true));
Check(truck.Result().passed && truck.Measurement.checked_left && truck.Measurement.checked_right && truck.Measurement.stopped_at_visibility_edge, "Safe truck observation failed");
var uncheckedTruck = new PedestrianEncounterTracker(2); uncheckedTruck.Tick(F(0)); uncheckedTruck.Tick(F(9, passed:true));
Check(!uncheckedTruck.Result().passed, "Unchecked truck crossing passed");
var blindTruck = new PedestrianEncounterTracker(2); var blind = F(0); blind.inside_blind_zone = true; blindTruck.Tick(blind); blindTruck.Tick(left); blindTruck.Tick(right); blindTruck.Tick(F(6,passed:true)); blindTruck.Tick(F(9,passed:true));
Check(!blindTruck.Result().passed && blindTruck.Measurement.entered_blind_zone, "Blind zone passage ignored despite later checking");
var earlyLook = new PedestrianEncounterTracker(2); var approachLook = F(-1); approachLook.looking_left = approachLook.looking_right = true; earlyLook.Tick(approachLook); earlyLook.Tick(F(0)); earlyLook.Tick(F(9, passed:true));
Check(!earlyLook.Measurement.checked_left && !earlyLook.Measurement.checked_right, "Occluded approach glance counted as visible road check");
var unsafeCar = new PedestrianEncounterTracker(3); unsafeCar.Tick(F(0, ttc:2)); unsafeCar.Tick(F(2, ttc:1)); unsafeCar.Tick(F(9, passed:true));
Check(!unsafeCar.Result().passed && unsafeCar.UnsafeGap, "Unsafe gap erased by later vehicle passage");
var waited = new PedestrianEncounterTracker(3); waited.Tick(F(-1)); waited.Tick(F(-1, passed:true)); waited.Tick(F(0, passed:true)); waited.Tick(F(2, passed:true)); waited.Tick(F(9, passed:true));
Check(waited.Result().passed && waited.Result().yielded, "Waiting for fast car failed");
var incomplete = new PedestrianEncounterTracker(0); incomplete.Tick(F(-1));
Check(!incomplete.Result().passed && incomplete.Measurement.outcome == "incomplete", "Incomplete event passed");
var bypass = new PedestrianEncounterTracker(0); var off = F(0, true); off.lateral_m = 5; bypass.Tick(off); bypass.Tick(F(9,true));
Check(!bypass.Result().passed, "Crosswalk bypass passed");
var contact = new PedestrianEncounterTracker(3); var collision = F(2,passed:true); collision.contact=true; contact.Tick(collision); contact.Tick(F(9,passed:true));
Check(!contact.Result().passed && contact.Result().collision, "Contact ignored");
var document = new ObservationSession { scenario_code = "pedestrian_route_v1" }; document.events.Add(red.Result());
var json = JsonSerializer.Serialize(document, ObservationFiles.Json); var restored = JsonSerializer.Deserialize<ObservationSession>(json, ObservationFiles.Json)!;
Check(restored.events[0].pedestrian.entry_signal == "RED", "Pedestrian metrics lost in JSON");
document.events[0].title = "=SUM(1,2)\"\n";
string path = Path.Combine(Path.GetTempPath(), "bup-pedestrian-" + Guid.NewGuid() + ".csv");
try { PedestrianReport.ExportCsv(document, path); string csv = File.ReadAllText(path); Check(csv.Contains("'=" ) && csv.Contains("\"\""), "CSV formula/quote escaping failed"); }
finally { File.Delete(path); }
var legacy = JsonSerializer.Deserialize<DrivingExperimentSettings>("{}", ObservationFiles.Json)!;
Check(!legacy.IsPedestrian && legacy.ScenarioKey == "five_event_city_v1", "Legacy settings no longer select driver");
Console.WriteLine($"PASS: {checks} pedestrian decision, waiting, phone, visibility, gap, interruption, JSON and CSV checks.");
