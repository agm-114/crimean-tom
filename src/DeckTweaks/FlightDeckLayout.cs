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
        public string? PointName;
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
    private readonly DeckAccess access;
    private readonly CheckBox routes = new() { Content = "Open routes", IsChecked = true };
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
            if (points.Count < 3) return;
            var lift = ini.readValue(section, "Elevator", "", performLogging: false);
            string name = ini.readValue(section, "Name", section, performLogging: false);
            if (lift.Length > 0) type = "Elevator";
            else if (ini.doesKeyExist(section, "RecoveryPoints")) type = "Landing";
            else if (name.IndexOf("apron", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("taxi", StringComparison.OrdinalIgnoreCase) >= 0) type = "Taxiway";
            areas.Add(new(name, type, points) { PointName = lift.Length > 0 ? lift : null });
        }
        Read("DeckOutline", "Outline");
        for (int i = 1; i <= ini.readValue("FlightDeck", "NumberOfDeckZones", 0, performLogging: false); i++)
            Read($"DeckZone{i}", ini.readValue($"DeckZone{i}", "Type", "Deck"));
        foreach (var section in new[] { "ParkingCenterlineGuides", "ParkingCenterlineTransitions", "ParkingCenterlineLoops" })
            if (ini.Data.TryGetValue(section, out var entries))
            foreach (var key in entries.Keys)
            {
                var guide = ini.readValue(section, key, new List<Vector3>(), performLogging: false);
                if (guide.Count is 2 or 4) areas.Add(new(key, "Guide", [.. ElevatorParkingBus.SampleJoin(guide)]));
            }
        foreach (var lift in __instance._elevators)
        {
            var join = ini.readValue(lift._sectionName, "ParkingTaxiwayJoin", new List<Vector3>(), performLogging: false);
            if (join.Count >= 2) areas.Add(new(lift._sectionName + " taxiway join", "Guide", join));
        }
        if (ParkingCenterline.Read(ini) != null)
            areas.Add(new("Landing centerline", "Guide", [ini.readValue("FlightDeck", "ParkingCenterlineStart", Vector3.zero),
                ini.readValue("FlightDeck", "ParkingCenterlineEnd", Vector3.zero)]));
        plans.Remove(__instance.FlightDeckTasks);
        plans.Add(__instance.FlightDeckTasks, new(__instance, areas));
    }

    internal static bool OnPlatform(LaunchTask task)
    {
        var lift = task._elevator;
        if (lift == null || task.Vehicle == null || !task.Vehicle.transform.IsChildOf(task._flightDeck._baseObject.transform)) return false;
        var pos = task._flightDeck._baseObject.transform.InverseTransformPoint(task.Vehicle.transform.position);
        if (plans.TryGetValue(task._flightDeck.FlightDeckTasks, out var plan) &&
            plan.Areas.FirstOrDefault(a => a.PointName == lift._sectionName) is { } platform)
        {
            bool inside = false;
            var vertices = platform.Points;
            for (int i = 0, j = vertices.Count - 1; i < vertices.Count; j = i++)
            {
                var a = vertices[i];
                var b = vertices[j];
                if ((a.z > pos.z) != (b.z > pos.z) && pos.x < (b.x - a.x) * (pos.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
            }
            return inside;
        }
        return lift.OccupyingObject == task.Vehicle || task._stateMachine.CurrentState is RaiseElevator;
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
        controls.Children.Add(routes);
        access = new DeckAccess(Draw);
        content.Children.Add(controls);
        content.Children.Add(access.Panel);
        content.Children.Add(new Viewbox { Child = map, MaxHeight = 270, Stretch = Stretch.Uniform });
        content.Children.Add(caption);
        page.Child = content;
        ops.Checked += (_, _) => page.Visibility = Visibility.Collapsed;
        layout.Checked += (_, _) => { page.Visibility = Visibility.Visible; Draw(); };
        mode.Click += (_, _) => { preview = (preview + 1) % 3; Draw(); };
        routes.Click += (_, _) => Draw();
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
        access.Bind(deck);
        var stands = RecoveryParking.Stands(deck);
        mode.Content = preview switch { 1 => "Helicopter packing", 2 => "Aircraft packing", _ => "Live deck" };
        var extent = plan.Areas.SelectMany(a => a.Points).Concat(deck._flightDeckPoints.Select(p => p._position)).ToList();
        if (extent.Count == 0) { caption.Text = "No deck points defined."; return; }
        float limit = extent.Min(p => p.z), xmax = extent.Max(p => p.x), xmin = extent.Min(p => p.x);
        float scale = Math.Min(812 / Math.Max(.01f, extent.Max(p => p.z) - limit), 210 / Math.Max(.01f, xmax - xmin));
        Point Project(Vector3 v) => new(24 + (v.z - limit) * scale, 130 + (v.x - (xmin + xmax) / 2) * scale);
        void Shape(IEnumerable<Vector3> vertices, Brush? fill, Brush line, string tip, string? select = null, float width = 1)
        {
            var points = vertices.Select(Project).ToArray();
            StreamGeometry geometry = new();
            using (var context = geometry.Open())
            {
                context.BeginFigure(points[0], fill != null, fill != null);
                foreach (var p in points.Skip(1)) context.LineTo(p, true, false);
                context.Close();
            }
            var shape = new Noesis.Path { Data = geometry, Fill = fill, Stroke = line, StrokeThickness = width, ToolTip = tip,
                IsHitTestVisible = select != null };
            if (select != null) shape.MouseLeftButtonDown += (_, e) => { access.Select(select); e.Handled = true; };
            map.Children.Add(shape);
        }
        var border = Brush(126, 134, 138);
        var amber = Brush(218, 163, 81);
        var green = Brush(101, 158, 124);
        var clear = new SolidColorBrush(BrushColor.FromArgb(0, 0, 0, 0));
        foreach (var a in plan.Areas.Where(a => a.Type != "Guide").OrderBy(a => a.Type == "Elevator"))
            Shape(a.Points, a.Type.ToLowerInvariant() switch {
                "parking" => Brush(49, 77, 62), "runway" => Brush(83, 62, 61), "elevator" => Brush(55, 108, 157),
                "landing" => Brush(77, 73, 87), "taxiway" => Brush(104, 82, 65),
                _ => Brush(55, 59, 61) }, border, a.Name, a.PointName);
        foreach (var guide in plan.Areas.Where(a => a.Type == "Guide"))
            Shape(guide.Points, null, Brush(159, 142, 93), guide.Name);
        var taxiColor = Brush(97, 119, 135);
        var openColor = Brush(106, 211, 163);
        var movingColor = Brush(251, 198, 98);
        int open = 0;
        bool openRoutes = preview == 0 && routes.IsChecked == true;
        foreach (var route in deck._taxiPaths)
        {
            if (route._from == null || route._to == null) continue;
            bool available = Free(route._from) && Free(route._to);
            Shape([route._from._position, .. route._waypoints, route._to._position], null,
                openRoutes && available ? taxiColor : Brush(83, 85, 90),
                $"{route._sectionName} · {(available ? "endpoints open" : "in use or closed")}", width: available ? 1.7f : 1);
        }
        static bool Free(FlightDeckPoint p) => !DeckAccess.Closed(p) && !p.IsOccupied && !p.IsBusy && !p.IsBlockedByPoint;
        if (openRoutes)
            foreach (var task in tasks)
            {
                if (task.Vehicle == null || task.Vehicle.IsDestroyed || task._stateMachine == null) continue;
                var pos = deck._baseObject.transform.InverseTransformPoint(task.Vehicle.transform.position);
                if (task._stateMachine.CurrentState is Taxi t && t._waypoints.Count > 0 &&
                    DeckClearance.Moving(deck, t))
                    Shape([pos, .. t._waypoints], null, movingColor, $"{task.Vehicle.DisplayNameShort} · assigned route", width: 2.4f);
                foreach (var (name, path) in RecoveryParking.OpenArrivals(task))
                {
                    Shape(path, null, openColor, name, width: 2.4f);
                    open++;
                }
                foreach (var (name, points) in LaunchStaging.OpenStandExits(task))
                {
                    Shape([pos, .. points], null, openColor, $"{task.Vehicle.DisplayNameShort} → {name}", width: 2.4f);
                    open++;
                }
            }
        foreach (var p in deck._flightDeckPoints.Where(p => p is LaunchPoint or RecoveryPoint or Elevator))
        {
            var v = p._position;
            // Co-located launch and landing markers occupy opposite halves of one square.
            float r = .033f;
            var a = v + new Vector3(-r,0,-r);
            var b = v + new Vector3(r,0,-r);
            var c = v + new Vector3(r,0,r);
            var d = v + new Vector3(-r,0,r);
            var color = DeckAccess.Closed(p) ? border : p is Elevator ? Brush(85, 162, 226) :
                p is LaunchPoint ? amber : Brush(124, 207, 178);
            Shape(p is Elevator ? [a,b,c,d] : p is LaunchPoint ? [a,c,d] : [a,b,c], color, border, p._sectionName, p._sectionName);
        }
        var units = tasks.Select(t => t.Vehicle).Where(a => a != null && !a.IsDestroyed && a.transform.IsChildOf(deck._baseObject.transform)).Distinct().ToArray();
        var sample = units.FirstOrDefault(a => preview == 1 ? a is Helicopter : a is Aircraft);
        int occupied = 0, fits = 0;
        foreach (var stand in stands)
        {
            if (stand.Bounds is not { } b) continue;
            Vector3 V(float x, float z) => new(x, stand.Position.y, z);
            Shape([V(b.Min.X,b.Min.Y),V(b.Max.X,b.Min.Y),V(b.Max.X,b.Max.Y),V(b.Min.X,b.Max.Y)], clear, stand.Closed ? border : green, stand.Name, stand.Name);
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
        if (openRoutes) caption.Text += $" · {open} open parking routes · assigned routes in gold";
        if (preview != 0 && sample != null && DeckClearance.ParkingSize(deck, sample) is var size && size != Vector4.zero)
            caption.Text += $" · {(size.x + size.y) * DeckClearance.MetersPerUnit:F1} × {(size.z + size.w) * DeckClearance.MetersPerUnit:F1} m with clearance";
    }
}
