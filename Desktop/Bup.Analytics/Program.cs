using System.Windows;
using Bup.Analytics.Core;

namespace Bup.Analytics;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--self-test")
        {
            try { SelfChecks.Run(args[1], args[2]); }
            catch (Exception exception) { File.WriteAllText(args[2], "FAIL: " + exception); Environment.ExitCode = 1; }
            return;
        }
        var application = new Application();
        using var previewStore = args.Length == 2 && args[0].StartsWith("--preview-analysis") ? new QueueStore(QueueConnection.Load()) : null;
        Window window = previewStore != null ? new AnalysisWindow(args[0] == "--preview-analysis-pedestrian" ? PreviewPedestrianAnalysis() : PreviewAnalysis(), previewStore) : new MainWindow();
        if (args.Length == 2 && args[0] is "--preview" or "--preview-pedestrian" or "--preview-analysis-pedestrian" or "--preview-analysis" or "--preview-analysis-details")
        {
            if (window is MainWindow main) main.PreparePreview(args[0] == "--preview-pedestrian");
            var root = (System.Windows.FrameworkElement)window.Content;
            root.Measure(new Size(1232, 780)); root.Arrange(new Rect(0, 0, 1232, 780)); root.UpdateLayout();
            root.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            root.UpdateLayout();
            if (args[0] == "--preview-analysis-details" && root is System.Windows.Controls.ScrollViewer scroll)
            {
                scroll.ScrollToVerticalOffset(1000);
                root.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); root.UpdateLayout();
            }
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(1232, 780, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var backdrop = new System.Windows.Media.DrawingVisual();
            using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(window.Background, null, new Rect(0, 0, 1232, 780));
            bitmap.Render(backdrop); bitmap.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var stream = File.Create(args[1]); encoder.Save(stream);
            return;
        }
        application.Run(window);
    }
    static QueueRow PreviewAnalysis()
    {
        var row = new QueueRow { id = Guid.NewGuid(), first_name = "Örnek", last_name = "Katılımcı", status = "tamamlandi", created_at = DateTimeOffset.Now };
        var session = new ObservationSession { session_id = row.id.ToString(), participant_code = "PREVIEW_ONLY", started_utc = DateTime.UtcNow.ToString("O"), status = "completed", speed_limit_kmh = 50, duration_s = 25,
            measurement_version = 2, monitored_signals = 2, monitored_crosswalks = 2, distance_measurement_basis = "collider_geometry" };
        for (int i = 0; i < 250; i++) session.samples.Add(new ObservationSample { time_s = i * 0.1f, speed_kmh = i < 100 ? 60 : 30, throttle = i < 100 ? 0.7f : 0.2f, brake = i is >= 100 and < 120 ? 0.8f : 0, phase = "Transit" });
        session.events.Add(new ObservationEvent { title = "Yaya geçidi", passed = true, reason = "Yayaya yol verildi", reaction_s = 1.2f, max_speed_kmh = 42,
            measurement_version = 2, approach_observed = true, reaction_status = "measured", brake_status = "measured", first_brake_distance_m = 25, stop_distance_m = 5,
            positives = new System.Collections.Generic.List<string> { "Yaya geçidinden önce durup yol verdi.", "Yaklaşma hızı koşullara uygundu." } });
        session.events.Add(new ObservationEvent { title = "Telefon bildirimi", passed = false, reason = "Telefon açıldı; hız sınırı aşıldı", reaction_s = -1, max_speed_kmh = 60, overspeed_s = 10,
            measurement_version = 2, approach_observed = true, reaction_status = "no_response", brake_status = "not_pressed", findings = new System.Collections.Generic.List<string> { "Telefon açıldı.", "Hız sınırı 10 saniye aşıldı." } });
        session.assessments.Add(new ObservationAssessment { kind = "signal_pass", outcome = "correct", location = "Doğu kavşağı", detail = "Durma çizgisini yeşil ışıkta geçti.", signal_state = "GREEN", first_brake_distance_m = 32, stop_distance_m = 4, speed_kmh = 25, time_s = 8 });
        session.assessments.Add(new ObservationAssessment { kind = "signal_pass", outcome = "error", location = "Batı kavşağı", detail = "Ön tampon durma çizgisini kırmızı ışıkta geçti.", signal_state = "RED", speed_kmh = 60, time_s = 18 });
        session.actions.Add(new ObservationAction { time_s = 5, kind = "phone_opened", detail = "Örnek olay kaydı" }); row.result = session; return row;
    }
    static QueueRow PreviewPedestrianAnalysis()
    {
        var row = new QueueRow { id = Guid.NewGuid(), first_name = "Örnek", last_name = "Yaya", status = "tamamlandi", created_at = DateTimeOffset.Now,
            configuration = new DrivingExperimentSettings { simulation_type = "pedestrian" } };
        row.result = new ObservationSession { session_id = row.id.ToString(), scenario_code = "pedestrian_route_v1", status = "completed", duration_s = 120, measurement_version = 2 };
        string[] titles = { "Yaya ışığı", "Telefon ve dikkat", "Kamyon ve görüş kontrolü", "Hızlı araç ve geçiş kararı" };
        for (int i = 0; i < 4; i++) row.result.events.Add(new ObservationEvent { scenario_id = i + 1, title = titles[i], passed = i != 1, yielded = i >= 2,
            reason = i == 1 ? "Geçiş sırasında oyun içi telefon kullanıldı." : "Olumlu geçiş davranışı kaydedildi.",
            pedestrian = new PedestrianEncounterMeasurement { entry_signal = i == 0 ? "GREEN" : "not_applicable", outcome = i == 1 ? "error" : "correct",
                waiting_s = i == 0 ? 4.2f : 2, phone_crossing_s = i == 1 ? 2.5f : 0, checked_left = i == 2, checked_right = i == 2, stopped_at_visibility_edge = i == 2,
                vehicle_distance_m = i >= 2 ? 12 : -1, vehicle_ttc_s = i >= 2 ? 1 : -1 } });
        return row;
    }
}
