using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Bup.Analytics.Core;
using Microsoft.Win32;

namespace Bup.Analytics;

public sealed class AnalysisWindow : Window
{
    readonly QueueStore store;
    QueueRow row;
    readonly StackPanel body = new() { Margin = new Thickness(30) };
    public AnalysisWindow(QueueRow row, QueueStore store)
    {
        this.row = row; this.store = store; Title = row.FullName + (row.configuration.IsPedestrian ? " • Yaya analizi" : " • Sürüş analizi");
        Width = 1050; Height = 860; MinWidth = 850; MinHeight = 650;
        Background = MainWindow.Paint("#F4F6FA"); FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Render();
    }
    void Render()
    {
        body.Children.Clear();
        body.Children.Add(MainWindow.Label(row.FullName, 30));
        body.Children.Add(MainWindow.Label($"{row.State}   ·   {row.Created}", 14, "#64748B"));
        body.Children.Add(MainWindow.Label(row.configuration.IsPedestrian
            ? $"Yaya · Tek güzergâh · Yürüme: {row.configuration.pedestrian_speed_mps:0.0} m/s · Hızlı araç: {row.configuration.fast_vehicle_speed_kmh:0} km/sa"
            : $"Araçlar: {row.Traffic}   ·   Trafik hızı: {row.configuration.traffic_speed_kmh:0} km/sa   ·   Hız sınırı: {row.configuration.speed_limit_kmh:0} km/sa", 13));
        var refresh = MainWindow.ActionButton("Analizi yenile", async () =>
        {
            try { row = await store.Detail(row.id); Render(); }
            catch (Exception exception) { MessageBox.Show(this, exception.Message, "Bağlantı"); }
        });
        body.Children.Add(refresh);
        var session = row.result;
        if (session == null)
        {
            body.Children.Add(MainWindow.Label(row.status == "bekliyor" ? "Oyun sıradaki simülasyonu beklerken bu kayıt otomatik alınacak."
                : row.status == "oynaniyor" ? "Simülasyon devam ediyor. Ölçümler oturum bitip veriler gönderildiğinde burada görünecek."
                : "Oyun bağlantısı kesildi. Yerel kayıt varsa oyun tekrar açıldığında aktarım yeniden denenecek.", 18));
            if (!string.IsNullOrWhiteSpace(row.end_reason)) body.Children.Add(MainWindow.Label(row.end_reason, 14, "#B45309"));
            return;
        }
        if (session.scenario_code == "pedestrian_route_v1") { AddPedestrianDetails(session); return; }
        var a = DrivingAnalysis.From(session);
        AddOverview(session, a);
        if (session.status != "completed") body.Children.Add(MainWindow.Label("Sürüş tamamlanmadı: " + session.end_reason, 14, "#B45309"));
        AddChart("Hız / zaman (km/sa)", session, s => s.speed_kmh, Math.Max(60, a.MaxSpeed), session.speed_limit_kmh);
        AddChart("Gaz ve fren / zaman", session, s => s.throttle, 1, null, s => s.brake);
        body.Children.Add(MainWindow.Label("Olay sonuçları", 21));
        body.Children.Add(Table(session.events.Select(e => new { Olay = e.title, Sonuç = e.passed ? "Başarılı" : "Başarısız", Neden = e.reason,
            Tepki = DrivingReport.Reaction(e, session), EnYüksekHız = e.max_speed_kmh.ToString("F1"), HızAşımı = e.overspeed_s.ToString("F1") + " s" }),
            ("Olay", "Olay"), ("Sonuç", "Sonuç"), ("Neden", "Neden"), ("Tepki", "Tepki"), ("Maks. hız", "EnYüksekHız"), ("Hız aşımı", "HızAşımı")));
        AddDrivingDetails(session);
        if (session.measurement_version >= 2) body.Children.Add(MainWindow.ActionButton("Ayrıntılı değerlendirmeyi CSV olarak kaydet", () =>
        {
            var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Degerlendirme_" + row.id.ToString()[..8] + ".csv" };
            if (dialog.ShowDialog(this) == true) DrivingAnalysis.ExportAssessmentsCsv(session, dialog.FileName); return Task.CompletedTask;
        }));
        body.Children.Add(MainWindow.Label("Davranış zaman çizelgesi", 21));
        body.Children.Add(Table(session.actions.OrderBy(x => x.time_s).Select(x => new { Zaman = x.time_s.ToString("F1") + " s", Davranış = x.kind, Ayrıntı = x.detail }),
            ("Zaman", "Zaman"), ("Davranış", "Davranış"), ("Ayrıntı", "Ayrıntı")));
        body.Children.Add(MainWindow.ActionButton("Ölçümleri CSV olarak kaydet", () =>
        {
            var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Surus_" + row.id.ToString()[..8] + ".csv" };
            if (dialog.ShowDialog(this) == true) DrivingAnalysis.ExportCsv(session, dialog.FileName); return Task.CompletedTask;
        }));
        body.Children.Add(MainWindow.Label("Sert fren eşiği −3 m/s². Hız aşımı örneklerden yaklaşık hesaplanır. Rota uzaklığı şerit ihlali ölçümü değildir.", 12, "#64748B"));
    }
    void AddDrivingDetails(ObservationSession session)
    {
        body.Children.Add(MainWindow.Label("Ayrıntılı sürüş değerlendirmesi", 22));
        var rules = session.assessments ?? new List<ObservationAssessment>();
        if (session.measurement_version < 2)
            body.Children.Add(MainWindow.Label("Bu eski sürüşte ışık, ilk fren mesafesi ve yaya geçidinde durma sensörleri kayıt yapmıyordu. Bu alanlar sıfır veya başarılı kabul edilmedi. Yeni ölçümler güncel oyunla yapılan yeni sürüşlerde oluşur.", 14, "#B45309"));
        else
        {
            if (session.distance_measurement_basis != "collider_geometry") body.Children.Add(MainWindow.Label("Araç geometrisi ölçülemedi; tampon mesafelerinde 2,4 m gövde varsayımı kullanıldı. Mesafeler yaklaşık değerlendirilmelidir.", 13, "#B45309"));
            body.Children.Add(MainWindow.Label(session.monitored_signals > 0
                ? $"Işık geçişleri: {rules.Count(r => r.kind == "signal_pass" && r.outcome == "correct")} doğru / {rules.Count(r => r.kind == "signal_pass" && r.outcome == "error")} kırmızı ihlali / {rules.Count(r => r.kind == "signal_pass" && r.outcome == "info")} ayrı inceleme. Kırmızı ışıkta çizgiden önce durma: {rules.Count(r => r.kind == "signal_stop")}"
                : "Bu sürüşte izlenebilen sinyal yaklaşımı bulunamadı; ışık geçişi puanlanmadı.", 15));
            body.Children.Add(MainWindow.Label($"Yaya geçidi üzerinde durma: {rules.Count(r => r.kind == "crosswalk_stop")}   ·   Riskli sollama girişimi: {rules.Count(r => r.kind == "overtake" && r.outcome == "error")}   ·   Riskli karşı şerit kullanımı: {rules.Count(r => r.kind == "opposing_lane" && r.outcome == "error")}", 15));
            if (rules.Count > 0) body.Children.Add(Table(rules.OrderBy(r => r.time_s).Select(r => new {
                Time = r.time_s.ToString("F1") + " s", Kind = DrivingReport.Kind(r.kind), Result = DrivingReport.Outcome(r.outcome), Place = r.location,
                Detail = r.detail, Light = DrivingReport.Light(r.signal_state), Brake = r.first_brake_distance_m >= 0 ? r.first_brake_distance_m.ToString("F1") + " m" : "Kaydedilmedi",
                Stop = r.stop_distance_m >= 0 ? r.stop_distance_m.ToString("F1") + " m" : "Durma kaydı yok", Speed = r.speed_kmh.ToString("F1") + " km/sa" }),
                ("Zaman", "Time"), ("Ölçüm", "Kind"), ("Sonuç", "Result"), ("Konum", "Place"), ("Ayrıntı", "Detail"), ("Işık", "Light"), ("İlk fren", "Brake"), ("Durma", "Stop"), ("Hız", "Speed")));
        }
        foreach (var e in session.events)
        {
            var card = new StackPanel { Margin = new Thickness(16) };
            card.Children.Add(MainWindow.Label(e.title + " · " + (e.passed ? "Başarılı" : "Başarısız"), 18));
            card.Children.Add(MainWindow.Label("Tepki: " + DrivingReport.Reaction(e, session), 14));
            card.Children.Add(MainWindow.Label("İlk fren (ön tampon → geçiş merkezi): " + DrivingReport.Brake(e), 14));
            card.Children.Add(MainWindow.Label("Durma mesafesi: " + (e.measurement_version < 2 ? "Eski kayıtta kaydedilmedi" : e.stop_distance_m >= 0 ? DrivingReport.Distance(e.stop_distance_m) : "Geçişten önce durma kaydı yok"), 14));
            if (e.winter_entry_speed_kmh >= 0)
                card.Children.Add(MainWindow.Label("Kış etabına giriş hızı: " + Metric(e.winter_entry_speed_kmh, "km/sa") +
                    " · İlk frenden duruşa kat edilen mesafe: " + Metric(e.winter_braking_travel_m, "m"), 14));
            if (e.measurement_version >= 2) card.Children.Add(MainWindow.Label("Yaya geçidi üstünde durma: " + (e.stopped_on_crossing ? "Evet" : e.approach_observed ? "Hayır (olay izlenirken)" : "Yaklaşma ölçümü eksik; değerlendirilemez"), 14));
            if (e.findings?.Count > 0) foreach (var finding in e.findings) card.Children.Add(MainWindow.Label("Hata: " + finding, 13, "#B91C1C"));
            else if (!e.passed) card.Children.Add(MainWindow.Label(e.reason, 13, "#B91C1C"));
            if (e.positives != null) foreach (var positive in e.positives) card.Children.Add(MainWindow.Label("Doğru / olumlu: " + positive, 13, "#047857"));
            body.Children.Add(new Border { Background = Brushes.White, BorderBrush = MainWindow.Paint("#E2E8F0"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 4, 0, 12), Child = card });
        }
        body.Children.Add(MainWindow.Label("Tepki süresi yayanın harekete başladığı andan ilk fren/yavaşlamaya kadardır. Önceden frenli/durmuş sürücü ayrı gösterilir. Işık fren/durma mesafeleri ön tampondan durma çizgisine ölçülür. Yaya geçidi bandı ±1,3 m; durma eşiği 1 km/sa altında en az 0,5 s. Sarı ışık ve ölçülmüş ek risk olmayan sollama otomatik hata sayılmaz. Sollama riski: yaklaşan karşı araç 30 m içinde veya yaya geçidi/sinyal kontrollü kavşak 30 m içinde. Göz bakışı ve ölçülmeyen trafik kuralları hakkında sonuç üretilmez.", 12, "#64748B"));
    }
    void AddPedestrianDetails(ObservationSession session)
    {
        int planned = session.planned_encounters > 0 ? session.planned_encounters : 4;
        body.Children.Add(MainWindow.Label($"{session.events.Count(e => e.pedestrian?.outcome == "correct")} olumlu / {planned} karşılaşma · {session.duration_s:F1} saniye", 22));
        if (session.status != "completed") body.Children.Add(MainWindow.Label("Oturum tamamlanmadı: " + session.end_reason, 14, "#B45309"));
        body.Children.Add(MainWindow.Label("Işık kararı, oyun içi telefon, görüş noktasında durma ve hızlı aracı bekleme ayrı ölçülür. Tamamlanmayan karşılaşmalar başarılı sayılmaz.", 14));
        foreach (var e in session.events)
        {
            var m = e.pedestrian;
            var card = new StackPanel { Margin = new Thickness(16) };
            card.Children.Add(MainWindow.Label(e.title + " · " + (m?.outcome == "incomplete" ? "Tamamlanmadı" : e.passed ? "Olumlu" : "Riskli davranış"), 19));
            card.Children.Add(MainWindow.Label(e.reason, 14, e.passed ? "#047857" : "#B45309"));
            if (m != null)
            {
                card.Children.Add(MainWindow.Label($"Geçiş öncesi durarak bekleme: {m.waiting_s:F1} sn · Geçişte telefon: {m.phone_crossing_s:F1} sn", 14));
                if (e.scenario_id == 1) card.Children.Add(MainWindow.Label("Yola girişte yaya ışığı: " + (m.entry_signal == "GREEN" ? "Yeşil" : m.entry_signal == "RED" ? "Kırmızı" : "Kaydedilmedi"), 14));
                if (e.scenario_id == 3)
                {
                    card.Children.Add(MainWindow.Label($"Görüş noktasında durma: {Yes(m.stopped_at_visibility_edge)} · Sol kontrol: {Yes(m.checked_left)} · Sağ kontrol: {Yes(m.checked_right)}", 14));
                    card.Children.Add(MainWindow.Label("Tanımlı kamyon ön bölgesine giriş: " + Yes(m.entered_blind_zone), 14));
                }
                if (e.scenario_id == 5)
                    card.Children.Add(MainWindow.Label("Araç görünür olduktan sonra ilk kamera yönelimi: " +
                        Metric(m.first_vehicle_look_s, "sn"), 14));
                if (e.scenario_id >= 3)
                {
                    card.Children.Add(MainWindow.Label("Yola girişte araç mesafesi: " + Metric(m.vehicle_distance_m, "m") + " · Geçiş noktasına varış süresi: " + Metric(m.vehicle_ttc_s, "sn"), 14));
                    card.Children.Add(MainWindow.Label("Araçla en küçük gövde aralığı: " + Metric(m.minimum_vehicle_distance_m, "m") + " · Aracın geçmesini bekleme: " + Yes(e.yielded) + " · Temas: " + Yes(e.collision), 14));
                }
            }
            body.Children.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 4, 0, 12), Child = card });
        }
        if (session.events.Count < planned) body.Children.Add(MainWindow.Label($"{planned - session.events.Count} karşılaşma için sonuç kaydı yok; değerlendirilmedi.", 14, "#B45309"));
        body.Children.Add(MainWindow.Label("Davranış zaman çizelgesi", 21));
        body.Children.Add(Table(session.actions.Select(a => new { Zaman = a.time_s.ToString("F1") + " sn", Davranış = a.kind, Ayrıntı = a.detail }), ("Zaman", "Zaman"), ("Davranış", "Davranış"), ("Ayrıntı", "Ayrıntı")));
        body.Children.Add(MainWindow.ActionButton("Yaya sonuçlarını CSV olarak kaydet", () =>
        {
            var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Yaya_" + row.id.ToString()[..8] + ".csv" };
            if (dialog.ShowDialog(this) == true) PedestrianReport.ExportCsv(session, dialog.FileName); return Task.CompletedTask;
        }));
        body.Children.Add(MainWindow.ActionButton("Yürüme ölçümlerini CSV olarak kaydet", () =>
        {
            var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Yaya_Olcum_" + row.id.ToString()[..8] + ".csv" };
            if (dialog.ShowDialog(this) == true) DrivingAnalysis.ExportCsv(session, dialog.FileName); return Task.CompletedTask;
        }));
        body.Children.Add(MainWindow.Label("Sol/sağ kontrol kamera yönüne dayanır; göz takibi veya tehlikenin fark edildiği ölçülmez. Telefon yalnızca oyun içindeki telefondur. Kamyon ön bölgesi bu yerleşime özel geometrik bir bölgedir; gerçek araçların bütün kör noktalarını temsil etmez. Görüş noktasında durma ≥0,5 sn, iki yöne bakma ayrı ayrı ≥0,25 sn; araç çatışma şeridinde 3 sn altı yaklaşma riskli kabul edilir.", 12, "#64748B"));
    }
    static string Yes(bool value) => value ? "Evet" : "Kaydedilmedi";
    static string Metric(float value, string unit) => value >= 0 ? value.ToString("F1") + " " + unit : "Uygulanmaz / kaydedilmedi";
    void AddOverview(ObservationSession session, DrivingAnalysis a)
    {
        body.Children.Add(MainWindow.Label("Sürüş özeti", 23));
        var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-5, 8, -5, 10) };
        void Card(string title, string value, string note, string color)
        {
            var content = new StackPanel { Margin = new Thickness(16) };
            content.Children.Add(MainWindow.Label(title, 13, "#64748B"));
            content.Children.Add(MainWindow.Label(value, 27, color));
            content.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, Foreground = MainWindow.Paint("#64748B"), FontSize = 12 });
            cards.Children.Add(new Border { Child = content, Background = Brushes.White, CornerRadius = new CornerRadius(12), Margin = new Thickness(5) });
        }
        Card("OLAY SONUÇLARI", $"{session.events.Count(e => e.passed)} / {session.events.Count}", "Kayıtlı olaylarda başarılı sonuç; genel sürücü puanı değildir.", "#0F766E");
        Card("ORTALAMA / EN YÜKSEK HIZ", session.samples.Count > 0 ? $"{a.AverageSpeed:F1} / {a.MaxSpeed:F1}" : "Veri yok", "km/sa · Ortalama, geçerli örnek aralıklarına göre hesaplanır.", "#0F172A");
        Card("HIZ SINIRI ÜZERİNDE", a.CoveredSeconds > 0 ? $"{a.OverspeedSeconds:F1} sn · %{100 * a.OverspeedSeconds / a.CoveredSeconds:F0}" : "Veri yok", "Geçerli ölçüm süresinin yaklaşık oranı; sınır +0,5 km/sa tolerans.", a.OverspeedSeconds > 0 ? "#B45309" : "#0F766E");
        Card("SERT FREN", a.CoveredSeconds > 0 ? a.HardBrakingEpisodes.ToString() : "Veri yok", "−3 m/s² altındaki yavaşlama dönemleri. Tek başına sürüş hatası sayılmaz.", "#0F172A");
        Card("TELEFON / TEMAS", $"{a.PhoneEvents} / {a.Contacts}", "Kaydedilen telefon açma ve fiziksel temas olaylarının sayısı.", a.PhoneEvents + a.Contacts > 0 ? "#B45309" : "#0F766E");
        Card("ÖLÇÜM KAPSAMI", $"{a.CoveredSeconds:F1} / {session.duration_s:F1} sn", "Geçerli örnek aralıkları / oturum süresi. Bir saniyeyi aşan boşluklar hesaplanmaz.", "#0F172A");
        body.Children.Add(cards);
        var errors = (session.assessments ?? new List<ObservationAssessment>()).Where(r => r.outcome == "error").ToList();
        var summary = errors.Count > 0
            ? "Çalışılacak konular: " + string.Join(" · ", errors.GroupBy(r => r.kind).Select(g => DrivingReport.Kind(g.Key) + " (" + g.Count() + ")"))
            : "Ayrıntılı kurallarda hata kaydı yok. Ölçülmeyen veya eksik kalan davranışlar hakkında başarı sonucu çıkarılmaz.";
        body.Children.Add(new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), Foreground = MainWindow.Paint("#475569") });
    }
    void AddChart(string title, ObservationSession session, Func<ObservationSample, double> value, double max, double? threshold = null, Func<ObservationSample, double>? second = null)
    {
        body.Children.Add(MainWindow.Label(title, 18));
        body.Children.Add(MainWindow.Label(second != null ? "Yeşil: gaz · Turuncu: fren · 0 = bırakılmış, 1 = tam basılı" : "Yeşil: hız · Kesik turuncu: hız sınırı · Noktalar: olay sonuçları", 12, "#64748B"));
        var canvas = new Canvas { Height = 240, Background = Brushes.White, Margin = new Thickness(0, 4, 0, 16), ClipToBounds = true };
        body.Children.Add(canvas);
        System.Windows.Input.MouseEventHandler? move = null, leave = null;
        canvas.SizeChanged += (_, _) =>
        {
            if (move != null) canvas.MouseMove -= move;
            if (leave != null) canvas.MouseLeave -= leave;
            canvas.Children.Clear();
            var samples = session.samples.Where(s => float.IsFinite(s.time_s) && s.time_s >= 0).OrderBy(s => s.time_s).ToList();
            if (samples.Count == 0) { canvas.Children.Add(MainWindow.Label("Bu oturumda grafik için ölçüm kaydı yok.", 14, "#64748B")); return; }
            if (canvas.ActualWidth < 100) return;
            double duration = Math.Max(1, Math.Max(session.duration_s, samples.Last().time_s));
            double left = 52, top = 25, bottom = 200, right = canvas.ActualWidth - 22;
            max = Math.Max(1, Math.Max(max, threshold ?? 0));
            double X(double t) => left + (right - left) * t / duration;
            double Y(double v) => bottom - (bottom - top) * Math.Clamp(v / max, 0, 1);
            void Label(string text, double x, double y) { var label = MainWindow.Label(text, 11, "#64748B"); Canvas.SetLeft(label, x); Canvas.SetTop(label, y); canvas.Children.Add(label); }
            for (int i = 0; i <= 4; i++)
            {
                double y = top + (bottom - top) * i / 4;
                canvas.Children.Add(new Line { X1 = left, X2 = right, Y1 = y, Y2 = y, Stroke = MainWindow.Paint("#E2E8F0") });
                Label((max * (4 - i) / 4).ToString(second != null ? "0.00" : "0"), 3, y - 9);
                Label((duration * i / 4).ToString("0.0") + " sn", X(duration * i / 4) - 20, bottom + 8);
            }
            if (threshold.HasValue)
            {
                canvas.Children.Add(new Line { X1 = left, X2 = right, Y1 = Y(threshold.Value), Y2 = Y(threshold.Value), Stroke = MainWindow.Paint("#D97706"), StrokeDashArray = new DoubleCollection { 5, 4 } });
                Label("Sınır " + threshold.Value.ToString("0") + " km/sa", left + 5, Y(threshold.Value) - 20);
            }
            void Draw(Func<ObservationSample, double> f, string color)
            {
                Polyline? line = null; double previous = -1;
                foreach (var sample in samples)
                {
                    double v = f(sample);
                    if (!double.IsFinite(v)) { line = null; continue; }
                    if (line == null || sample.time_s - previous > 1)
                    { line = new Polyline { Stroke = MainWindow.Paint(color), StrokeThickness = 2 }; canvas.Children.Add(line); }
                    line.Points.Add(new Point(X(sample.time_s), Y(v))); previous = sample.time_s;
                }
            }
            Draw(value, "#0F766E"); if (second != null) Draw(second, "#DC6B42");
            if (second == null) foreach (var e in session.events.Where(e => e.time_s >= 0 && e.time_s <= duration))
            {
                var marker = new Ellipse { Width = 10, Height = 10, Fill = MainWindow.Paint(e.passed ? "#059669" : "#DC2626"), ToolTip = $"{e.time_s:F1} sn · {e.title}\n{e.reason}\nTepki: {DrivingReport.Reaction(e, session)}" };
                Canvas.SetLeft(marker, X(e.time_s) - 5); Canvas.SetTop(marker, top - 13); canvas.Children.Add(marker);
            }
            var cursor = new Line { Y1 = top, Y2 = bottom, Stroke = MainWindow.Paint("#94A3B8"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            canvas.Children.Add(cursor);
            move = (_, ev) =>
            {
                double t = Math.Clamp((ev.GetPosition(canvas).X - left) / (right - left), 0, 1) * duration;
                var nearest = samples.MinBy(s => Math.Abs(s.time_s - t))!;
                cursor.X1 = cursor.X2 = X(nearest.time_s); cursor.Visibility = Visibility.Visible;
                canvas.ToolTip = $"{nearest.time_s:F1} sn · Hız {nearest.speed_kmh:F1} km/sa\nGaz %{nearest.throttle * 100:F0} · Fren %{nearest.brake * 100:F0}\nRota: {nearest.route_m:F1} m";
            };
            leave = (_, _) => cursor.Visibility = Visibility.Collapsed;
            canvas.MouseMove += move; canvas.MouseLeave += leave;
        };
    }
    static DataGrid Table(System.Collections.IEnumerable rows, params (string title, string path)[] columns)
    {
        var table = new DataGrid { ItemsSource = rows, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, MaxHeight = 380, MinHeight = 90, Background = Brushes.White, BorderBrush = MainWindow.Paint("#E2E8F0"), Margin = new Thickness(0, 4, 0, 18) };
        var text = new Style(typeof(TextBlock)); text.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap)); text.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(5)));
        foreach (var c in columns) table.Columns.Add(new DataGridTextColumn { Header = c.title, Binding = new Binding(c.path), ElementStyle = text, MinWidth = c.path is "Detail" or "Neden" ? 260 : 95, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        return table;
    }
}
