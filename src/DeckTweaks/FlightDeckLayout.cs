using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Noesis;
using SeaPower;
using UnityEngine;
using BrushColor = Noesis.Color;
using Vector4 = UnityEngine.Vector4;

namespace DeckTweaks;

[HarmonyPatch]
internal class FlightDeckLayout
{
    private class Area(string name, string type, List<Vector3> points)
    {
        public string Name { get; } = name;
        public string Type { get; } = type;
        public List<Vector3> Points { get; } = points;
    }
    private class Plan(FlightDeck deck, List<Area> areas)
    {
        public FlightDeck Deck { get; } = deck;
        public List<Area> Areas { get; } = areas;
    }
    private static readonly ConditionalWeakTable<ObservableCollection<FlightDeckTask>, Plan> plans = new();
    private readonly ListView list;
    private readonly Canvas map = new() { Width = 860, Height = 260 };
    private readonly TextBlock caption = new();
    private readonly CheckBox spacing = new() { Content = "Show clearance", IsChecked = true };
    private readonly Button mode = new() { Content = "Live deck" };
    private readonly Border page = new() { Background = Brush(36, 38, 41), Visibility = Visibility.Collapsed };
    private int preview;
    private float refreshAt;

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.LoadFromInI))]
    private static void ReadPlan(FlightDeck __instance, IniHandler ini)
    {
        List<Area> areas = [];
        void Read(string section, string type)
        {
            int count = ini.readValue(section, "NumberOfPoints", 0, performLogging: false);
            List<Vector3> points = [];
            for (int i = 1; i <= count; i++) points.Add(ini.readValue(section, $"Point{i}", Vector3.zero));
            if (points.Count >= 3) areas.Add(new(ini.readValue(section, "Name", section, performLogging: false), type, points));
        }
        Read("DeckOutline", "Outline");
        for (int i = 1; i <= ini.readValue("FlightDeck", "NumberOfDeckZones", 0, performLogging: false); i++)
            Read($"DeckZone{i}", ini.readValue($"DeckZone{i}", "Type", "Deck"));
        plans.Remove(__instance.FlightDeckTasks);
        plans.Add(__instance.FlightDeckTasks, new(__instance, areas));
    }

    internal static void Attach(ListView list)
    {
        if (VisualTreeHelper.GetParent(list) is Grid grid) _ = new FlightDeckLayout(list, grid);
    }

    private FlightDeckLayout(ListView list, Grid grid)
    {
        this.list = list;
        var overlay = new DockPanel { Margin = list.Margin };
        Grid.SetRow(overlay, Grid.GetRow(list));
        Grid.SetColumn(overlay, Grid.GetColumn(list));
        Grid.SetRowSpan(overlay, Grid.GetRowSpan(list));
        Grid.SetColumnSpan(overlay, Grid.GetColumnSpan(list));
        overlay.SetBinding(UIElement.VisibilityProperty, new Binding("Visibility") { Source = list });
        StackPanel tabs = new() { Orientation = Orientation.Horizontal, Height = 28 };
        var tabTemplate = (ControlTemplate)GUI.ParseXaml("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="RadioButton">
              <Border x:Name="Tab" Background="#242629" BorderThickness="0,2,0,0" BorderBrush="Transparent" Padding="10,3">
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="Tab" Property="BorderBrush" Value="#BC5145"/></Trigger>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Tab" Property="Background" Value="#393C3E"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        var ops = new RadioButton { Content = "Operations", Template = tabTemplate, IsChecked = true };
        var layout = new RadioButton { Content = "Deck layout", Template = tabTemplate };
        tabs.Children.Add(ops);
        tabs.Children.Add(layout);
        DockPanel.SetDock(tabs, Dock.Top);
        overlay.Children.Add(tabs);
        overlay.Children.Add(page);
        var m = list.Margin;
        list.Margin = new Thickness(m.Left, m.Top + 28, m.Right, m.Bottom);
        grid.Children.Add(overlay);
        StackPanel content = new();
        StackPanel controls = new() { Orientation = Orientation.Horizontal };
        controls.Children.Add(mode);
        controls.Children.Add(spacing);
        content.Children.Add(controls);
        content.Children.Add(new Viewbox { Child = map, MaxHeight = 270, Stretch = Stretch.Uniform });
        content.Children.Add(caption);
        page.Child = content;
        ops.Checked += (_, _) => page.Visibility = Visibility.Collapsed;
        layout.Checked += (_, _) => { page.Visibility = Visibility.Visible; Draw(); };
        mode.Click += (_, _) => { preview = (preview + 1) % 3; Draw(); };
        spacing.Click += (_, _) => Draw();
        page.LayoutUpdated += (_, _) =>
        {
            if (!page.IsVisible || Time.unscaledTime < refreshAt) return;
            Draw();
        };
    }

    private static SolidColorBrush Brush(byte r, byte g, byte b) => new(BrushColor.FromRgb(r, g, b));

    private void Draw()
    {
        refreshAt = Time.unscaledTime + 1;
        map.Children.Clear();
        if (list.ItemsSource is not ObservableCollection<FlightDeckTask> tasks || !plans.TryGetValue(tasks, out var plan)) return;
        var deck = plan.Deck;
        var stands = RecoveryParking.Stands(deck);
        mode.Content = preview switch { 1 => "Helicopter packing", 2 => "Aircraft packing", _ => "Live deck" };
        var extent = plan.Areas.SelectMany(a => a.Points).Concat(deck._flightDeckPoints.Select(p => p._position)).ToList();
        if (extent.Count == 0) { caption.Text = "No deck points defined."; return; }
        float limit = extent.Min(p => p.z), xmax = extent.Max(p => p.x), xmin = extent.Min(p => p.x);
        float scale = Math.Min(812 / Math.Max(.01f, extent.Max(p => p.z) - limit), 210 / Math.Max(.01f, xmax - xmin));
        Point Project(Vector3 v) => new(24 + (v.z - limit) * scale, 130 + (v.x - (xmin + xmax) / 2) * scale);
        void Shape(IEnumerable<Vector3> vertices, Brush? fill, Brush line, string tip)
        {
            var points = vertices.Select(Project).ToArray();
            StreamGeometry geometry = new();
            using (var context = geometry.Open())
            {
                context.BeginFigure(points[0], fill != null, fill != null);
                foreach (var p in points.Skip(1)) context.LineTo(p, true, false);
                context.Close();
            }
            map.Children.Add(new Noesis.Path { Data = geometry, Fill = fill, Stroke = line, StrokeThickness = 1, ToolTip = tip });
        }
        var border = Brush(126, 134, 138);
        var amber = Brush(218, 163, 81);
        var green = Brush(101, 158, 124);
        var clear = new SolidColorBrush(BrushColor.FromArgb(0, 0, 0, 0));
        foreach (var a in plan.Areas)
            Shape(a.Points, a.Type.ToLowerInvariant() switch {
                "parking" => Brush(49, 77, 62), "runway" => Brush(83, 62, 61), "elevator" => Brush(60, 78, 91),
                _ => Brush(55, 59, 61) }, border, a.Name);
        var taxiColor = Brush(97, 119, 135);
        foreach (var route in deck._taxiPaths)
            if (route._from != null && route._to != null)
                Shape([route._from._position, .. route._waypoints, route._to._position], null, taxiColor, route._sectionName);
        foreach (var p in deck._launchPoints)
        {
            Vector3 v = p._position;
            Shape([v+new Vector3(-.025f,0,-.025f), v+new Vector3(.025f,0,-.025f), v+new Vector3(0,0,.035f)], amber, amber, p._sectionName);
        }
        var units = tasks.Select(t => t.Vehicle).Where(a => a != null && !a.IsDestroyed && a.transform.IsChildOf(deck._baseObject.transform)).Distinct().ToArray();
        var sample = units.FirstOrDefault(a => preview == 1 ? a is Helicopter : a is Aircraft);
        int occupied = 0, fits = 0;
        foreach (var stand in stands)
        {
            if (stand.Bounds is not { } b) continue;
            Vector3 V(float x, float z) => new(x, stand.Position.y, z);
            Shape([V(b.Min.X,b.Min.Y),V(b.Max.X,b.Min.Y),V(b.Max.X,b.Max.Y),V(b.Min.X,b.Max.Y)], clear, green, stand.Name);
            if (!stand.Available) occupied++;
            if (preview == 0 || sample == null || !stand.Accepts(sample._obp._objectIniName, sample is Helicopter)) continue;
            var s = DeckClearance.ParkingSize(deck,sample);
            if (s == Vector4.zero) continue;
            foreach (float h in stand.Headings)
            {
                if (!b.TryCenter(s.x,s.y,s.z,s.w,h,out var center)) continue;
                DrawAircraft(V(center.X, center.Y), h, s, stand.Name, sample, parked: true);
                fits++;
                break;
            }
        }
        void DrawAircraft(Vector3 at, float yaw, Vector4 s, string name, ObjectBase aircraft, bool parked)
        {
            var rotation = Quaternion.Euler(0,yaw,0);
            Vector3 P(float x,float z) => at + rotation * new Vector3(x,0,z);
            if (spacing.IsChecked == true && s != Vector4.zero)
                Shape([P(-s.z,s.x),P(s.w,s.x),P(s.w,-s.y),P(-s.z,-s.y)],clear,amber,name);
            bool folded = parked && DeckClearance.FoldsRotors(aircraft);
            var icon = aircraft is not Helicopter ? BoardAircraftIcon.Fighter
                : folded ? BoardAircraftIcon.FoldedHelicopter : BoardAircraftIcon.Helicopter;
            float span = s.z + s.w, length = s.x + s.y;
            var center = Project(P((s.w - s.z) / 2, (s.x - s.y) / 2));
            map.Children.Add(icon.Draw(center, span > 0 ? span * scale : folded ? 4 : 9,
                length > 0 ? length * scale : 13, yaw, amber, name));
        }
        if (preview == 0)
            foreach (var a in units)
                DrawAircraft(deck._baseObject.transform.InverseTransformPoint(a.transform.position),
                    (Quaternion.Inverse(deck._baseObject.transform.rotation)*a.transform.rotation).eulerAngles.y,
                    DeckClearance.DisplaySize(deck, a), a.DisplayNameShort, a, RecoveryParking.IsParked(deck, a));
        caption.Text = preview == 0 ? $"{occupied} / {stands.Count} parking stands reserved" : sample == null
            ? "Move an aircraft of this type onto the deck to measure its colliders."
            : $"{sample.DisplayNameShort} · {fits} compatible stands" + (DeckClearance.FoldsRotors(sample) ? " · rotors folded" : "");
        if (preview != 0 && sample != null && DeckClearance.ParkingSize(deck, sample) is var size && size != Vector4.zero)
            caption.Text += $" · {(size.x + size.y) * DeckClearance.MetersPerUnit:F1} × {(size.z + size.w) * DeckClearance.MetersPerUnit:F1} m with clearance";
    }
}
