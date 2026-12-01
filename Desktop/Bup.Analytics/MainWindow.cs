using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bup.Analytics.Core;
namespace Bup.Analytics;

public sealed class MainWindow : Window
{
    readonly DataGrid simulations = new();
    readonly TextBox firstName = Input(), lastName = Input(), same = Input("12"), oncoming = Input("8"), traffic = Input("30"), limit = Input("50");
    readonly TextBlock connection = Label("Bağlanıyor…", 12, "#64748B"), counts = Label("Simülasyon kayıtları", 13, "#64748B");
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly Button create;
    readonly ComboBox simulationType = new() { ItemsSource = new[] { "Sürücü", "Yaya" }, SelectedIndex = 0, MinHeight = 36, Margin = new Thickness(0, 0, 0, 12) };
    readonly TextBox walkSpeed = Input("1.5"), fastSpeed = Input("50"), redSeconds = Input("8");
    readonly StackPanel driverSettings = new(), pedestrianSettings = new();
    QueueStore? store;
    bool refreshing, saving;
    Guid pendingId = Guid.NewGuid();
    string pendingBody = "";
    public MainWindow()
    {
        Title = "BUP • Simülasyonlar"; Width = 1280; Height = 820; MinWidth = 1050; MinHeight = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Paint("#F4F6FA"); Foreground = Paint("#17243A"); FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        var root = new DockPanel { Margin = new Thickness(30) }; Content = root;
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
        heading.Children.Add(Label("BUP  /  SÜRÜCÜ VE YAYA ARAŞTIRMASI", 11, "#0F766E"));
        heading.Children.Add(Label("Simülasyonlar", 32));
        heading.Children.Add(Label("Sürücü veya yaya simülasyonu oluştur. Açık oyun sıradaki oturumu otomatik başlatsın.", 14, "#64748B"));
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        connection.Margin = new Thickness(0, 16, 0, 0);
        DockPanel.SetDock(connection, Dock.Bottom); root.Children.Add(connection);
        var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition()); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) }); root.Children.Add(body);
        var list = new DockPanel { Margin = new Thickness(0, 0, 22, 0) };
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var refresh = ActionButton("Yenile", Refresh); refresh.Padding = new Thickness(18, 8, 18, 8);
        DockPanel.SetDock(refresh, Dock.Right); toolbar.Children.Add(refresh); toolbar.Children.Add(counts);
        DockPanel.SetDock(toolbar, Dock.Top); list.Children.Add(toolbar);
        var hint = Label("Ayrıntılı analiz için bir simülasyona çift tıkla.", 12, "#64748B"); hint.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(hint, Dock.Bottom); list.Children.Add(hint);
        ConfigureGrid(); list.Children.Add(simulations); body.Children.Add(list);
        var form = new StackPanel { Margin = new Thickness(22) };
        form.Children.Add(Label("Yeni simülasyon", 21)); form.Children.Add(Label("Katılımcı bilgileri", 12, "#64748B"));
        Pair(form, "İsim", firstName, "Soyisim", lastName);
        form.Children.Add(Label("Simülasyon türü", 12, "#64748B")); form.Children.Add(simulationType);
        form.Children.Add(Label("Simülasyon ayarları", 17));
        Pair(driverSettings, "Aynı yönde araç", same, "Karşı yönde araç", oncoming);
        Pair(driverSettings, "Araç hızı (km/sa)", traffic, "Hız sınırı (km/sa)", limit);
        Field(pedestrianSettings, "Yürüme hızı (0,8–2,5 m/s)", walkSpeed);
        Pair(pedestrianSettings, "Hızlı araç (30–70 km/sa)", fastSpeed, "Kırmızı süre (4–20 sn)", redSeconds);
        pedestrianSettings.Children.Add(Label("Tek güzergâh: yaya ışığı, telefon bildirimi, kamyonun görüşü kapattığı geçiş ve hızlı araç. WASD + fare, P: telefon.", 12, "#64748B"));
        pedestrianSettings.Visibility = Visibility.Collapsed;
        form.Children.Add(driverSettings); form.Children.Add(pedestrianSettings);
        simulationType.SelectionChanged += (_, _) => { driverSettings.Visibility = simulationType.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed; pedestrianSettings.Visibility = simulationType.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed; };
        create = ActionButton("Simülasyon oluştur", Create, true); form.Children.Add(create);
        form.Children.Add(Label("Kaydedilince Bekliyor olur. Oyunda başka bir işlem yapman gerekmez.", 12, "#64748B"));
        var card = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(14), BorderBrush = Paint("#E2E8F0"), BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        Grid.SetColumn(card, 1); body.Children.Add(card);
        Loaded += async (_, _) => { await Refresh(); timer.Start(); };
        timer.Tick += async (_, _) => await Refresh(); Closed += (_, _) => { timer.Stop(); store?.Dispose(); };
    }
    async Task Refresh()
    {
        if (refreshing) return; refreshing = true;
        try
        {
            store ??= new QueueStore(QueueConnection.Load());
            var selected = (simulations.SelectedItem as QueueRow)?.id;
            var rows = await store.List(); simulations.ItemsSource = rows;
            simulations.SelectedItem = rows.FirstOrDefault(r => r.id == selected);
            counts.Text = $"{rows.Count} simülasyon   •   {rows.Count(r => r.status == "bekliyor")} bekliyor   •   {rows.Count(r => r.status == "oynaniyor")} oynanıyor";
            connection.Text = "● Bağlı  ·  Liste otomatik güncelleniyor"; connection.Foreground = Paint("#0F766E");
        }
        catch (Exception exception) { connection.Text = exception.Message; connection.Foreground = Paint("#B45309"); }
        finally { refreshing = false; }
    }
    async Task Create()
    {
        if (saving) return;
        try
        {
            string first = firstName.Text.Trim(), last = lastName.Text.Trim();
            if (first.Length is < 1 or > 80 || last.Length is < 1 or > 80) throw new InvalidOperationException("İsim ve soyisim gir (en fazla 80 karakter).");
            var configuration = simulationType.SelectedIndex == 1
                ? new DrivingExperimentSettings { simulation_type = "pedestrian", same_direction_cars = 0, oncoming_cars = 0,
                    pedestrian_speed_mps = DecimalNumber(walkSpeed, 0.8f, 2.5f), fast_vehicle_speed_kmh = Number(fastSpeed, 30, 70), pedestrian_red_seconds = Number(redSeconds, 4, 20) }
                : new DrivingExperimentSettings { same_direction_cars = Number(same, 0, 20), oncoming_cars = Number(oncoming, 0, 20), traffic_speed_kmh = Number(traffic, 10, 50), speed_limit_kmh = Number(limit, 10, 120) };
            string body = JsonSerializer.Serialize(new { first, last, configuration }, ObservationFiles.Json);
            if (pendingBody != body) { pendingId = Guid.NewGuid(); pendingBody = body; }
            saving = true; create.IsEnabled = false;
            store ??= new QueueStore(QueueConnection.Load());
            await store.Call<JsonElement>("create", new { id = pendingId, first_name = first, last_name = last, configuration });
            firstName.Clear(); lastName.Clear(); pendingBody = ""; await Refresh();
        }
        catch (Exception exception) { connection.Text = exception.Message; connection.Foreground = Paint("#B45309"); }
        finally { saving = false; create.IsEnabled = true; }
    }
    void ConfigureGrid()
    {
        simulations.ItemsSource = Array.Empty<QueueRow>();
        simulations.AutoGenerateColumns = false; simulations.IsReadOnly = true; simulations.CanUserAddRows = false; simulations.SelectionMode = DataGridSelectionMode.Single;
        simulations.RowHeight = 64; simulations.ColumnHeaderHeight = 44; simulations.GridLinesVisibility = DataGridGridLinesVisibility.None;
        simulations.HeadersVisibility = DataGridHeadersVisibility.Column; simulations.Background = Brushes.White; simulations.BorderBrush = Paint("#E2E8F0");
        simulations.RowBackground = Brushes.White; simulations.AlternatingRowBackground = Paint("#FAFBFD");
        var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        header.Setters.Add(new Setter(Control.BackgroundProperty, Paint("#EBF0F6"))); header.Setters.Add(new Setter(Control.ForegroundProperty, Paint("#64748B")));
        header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(14, 10, 14, 10))); simulations.ColumnHeaderStyle = header;
        var cell = new Style(typeof(DataGridCell)); cell.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(14, 8, 8, 8)));
        cell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0))); cell.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center)); simulations.CellStyle = cell;
        Column("İsim Soyisim", "FullName", 2); Column("Tür", "Type", 0.8); Column("Oluşturulma", "Created", 1.5);
        var tag = new FrameworkElementFactory(typeof(Border)); tag.SetValue(Border.CornerRadiusProperty, new CornerRadius(10)); tag.SetValue(Border.PaddingProperty, new Thickness(12, 6, 12, 6));
        tag.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left); tag.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        tag.SetBinding(Border.BackgroundProperty, new Binding("StateColor"));
        var text = new FrameworkElementFactory(typeof(TextBlock)); text.SetBinding(TextBlock.TextProperty, new Binding("State")); text.SetBinding(TextBlock.ForegroundProperty, new Binding("StateInk"));
        text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold); tag.AppendChild(text);
        simulations.Columns.Add(new DataGridTemplateColumn { Header = "Durum", CellTemplate = new DataTemplate { VisualTree = tag }, Width = new DataGridLength(1.4, DataGridLengthUnitType.Star) });
        Column("Araçlar", "Traffic", 1.6);
        simulations.MouseDoubleClick += async (_, args) =>
        {
            if (args.OriginalSource is not DependencyObject origin || ItemsControl.ContainerFromElement(simulations, origin) is not DataGridRow || simulations.SelectedItem is not QueueRow row) return;
            try { store ??= new QueueStore(QueueConnection.Load()); new AnalysisWindow(await store.Detail(row.id), store) { Owner = this }.Show(); }
            catch (Exception exception) { connection.Text = exception.Message; }
        };
    }
    void Column(string title, string path, double width) => simulations.Columns.Add(new DataGridTextColumn { Header = title, Binding = new Binding(path), Width = new DataGridLength(width, DataGridLengthUnitType.Star) });
    static int Number(TextBox box, int min, int max) => int.TryParse(box.Text, out var n) && n >= min && n <= max ? n : throw new InvalidOperationException($"{min}–{max} aralığında tam sayı gir.");
    static float DecimalNumber(TextBox box, float min, float max) => float.TryParse(box.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && float.IsFinite(n) && n >= min && n <= max ? n : throw new InvalidOperationException($"{min}–{max} aralığında sayı gir.");
    internal static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    internal static TextBlock Label(string text, double size = 14, string color = "#17243A") => new() { Text = text, FontSize = size, Foreground = Paint(color), Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };
    static TextBox Input(string text = "") => new() { Text = text, MinHeight = 36, Padding = new Thickness(9), BorderBrush = Paint("#D9E1EC"), Background = Paint("#FAFBFD"), Margin = new Thickness(0, 0, 0, 10) };
    static void Field(Panel panel, string label, TextBox input) { panel.Children.Add(Label(label, 12, "#64748B")); panel.Children.Add(input); }
    static void Pair(Panel parent, string a, TextBox first, string b, TextBox second)
    {
        var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel { Margin = new Thickness(0, 0, 8, 0) }; var right = new StackPanel();
        Field(left, a, first); Field(right, b, second); row.Children.Add(left); Grid.SetColumn(right, 1); row.Children.Add(right); parent.Children.Add(row);
    }
    internal void PreparePreview(bool pedestrian = false)
    {
        simulationType.SelectedIndex = pedestrian ? 1 : 0;
        simulations.ItemsSource = new[] {
            new QueueRow { first_name = "Örnek", last_name = "Katılımcı 1", created_at = DateTimeOffset.Now, status = "bekliyor", configuration = new DrivingExperimentSettings { simulation_type = "pedestrian" } },
            new QueueRow { first_name = "Örnek", last_name = "Katılımcı 2", created_at = DateTimeOffset.Now, status = "oynaniyor" },
            new QueueRow { first_name = "Örnek", last_name = "Katılımcı 3", created_at = DateTimeOffset.Now, status = "tamamlandi" } };
        counts.Text = "Örnek görünüm · Veritabanına kayıt yapılmaz"; connection.Text = "Tasarım önizlemesi";
    }
    internal static Button ActionButton(string text, Func<Task> action, bool primary = false)
    {
        var button = new Button { Content = text, Padding = new Thickness(18, 12, 18, 12), Margin = new Thickness(0, 10, 0, 10), BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
            Background = Paint(primary ? "#0F766E" : "#E7EDF4"), Foreground = primary ? Brushes.White : Paint("#17243A") };
        button.Click += async (_, _) => await action(); return button;
    }
}
