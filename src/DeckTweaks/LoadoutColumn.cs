using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using DeckTweaks.Preparation;
using HarmonyLib;
using Noesis;
using UI;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;

namespace DeckTweaks;

[HarmonyPatch(typeof(MainGameView), MethodType.Constructor)]
internal static class LoadoutColumn
{
    private const string PickerTag = "DeckTweaks.Loadout";
    private const string StateTag = "DeckTweaks.State";
    private const string TimingTag = "DeckTweaks.Timing";
    private const string ActionsTag = "DeckTweaks.Actions";
    private const float LoadoutWidth = 180;
    private static readonly ConditionalWeakTable<PendingLaunchTask, TaskLoadout> Rows = new();
    private static readonly ConditionalWeakTable<FrameworkElement, TaskLoadout> BoundRows = new();
    private static bool registered;

    private static void Postfix()
    {
        if (registered) return;
        EventManager.RegisterClassHandler(typeof(ListView), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnListLoaded));
        EventManager.RegisterClassHandler(typeof(ComboBox), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnPickerLoaded));
        EventManager.RegisterClassHandler(typeof(Border), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnCellLoaded));
        EventManager.RegisterClassHandler(typeof(ComboBoxItem), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(OnOptionLoaded));
        registered = true;
    }

    private static void OnListLoaded(object sender, RoutedEventArgs args)
    {
        if (!Equals(sender, args.Source)) return;
        if (sender is not ListView { View: GridView view } list
            || list.ItemsSource is not ObservableCollection<FlightDeckTask>
            || view.Columns.Count < 5 || view.Columns.Any(column => column.Header is Grid { Tag: TimingTag })) return;
        list.Background = TableBrush;
        var actions = view.Columns[4];
        list.Resources[ActionsTag] = actions.CellTemplate;
        actions.CellTemplate = (DataTemplate)GUI.ParseXaml("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <Border Tag="DeckTweaks.Actions" VerticalAlignment="Center"/>
            </DataTemplate>
            """);
        view.Columns[0].DisplayMemberBinding = null;
        view.Columns[0].CellTemplate = (DataTemplate)GUI.ParseXaml("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <Border Tag="DeckTweaks.State" Background="Transparent" Padding="4,2"/>
            </DataTemplate>
            """);
        GridViewColumn info = view.Columns[3];
        info.Header = GUI.ParseXaml("""
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Tag="DeckTweaks.Timing">
                <Grid.ColumnDefinitions>
                    <ColumnDefinition Width="180"/>
                    <ColumnDefinition Width="*"/>
                </Grid.ColumnDefinitions>
                <TextBlock Text="Loadout" HorizontalAlignment="Center"/>
                <TextBlock Grid.Column="1" Text="Info" HorizontalAlignment="Center"/>
            </Grid>
            """);
        info.DisplayMemberBinding = null;
        info.CellTemplate = (DataTemplate)GUI.ParseXaml("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <Border Tag="DeckTweaks.Timing" VerticalAlignment="Center"/>
            </DataTemplate>
            """);
        // Noesis keeps the original cell presenters for rows realized before Loaded.
        var columns = view.Columns.ToArray();
        view.Columns.Clear();
        foreach (var column in columns) view.Columns.Add(column);
        void SizeColumns()
        {
            // The native grid sizes to the longest Info string. Reserve the order picker first.
            float width = list.ActualWidth - 22;
            if (width < 1) return;
            float actionsWidth = Math.Clamp(width * .22f, 128f, 220f);
            float body = Math.Max(0, width - actionsWidth);
            columns[0].Width = body * .20f;
            columns[1].Width = body * .09f;
            columns[2].Width = body * .19f;
            info.Width = body * .52f;
            actions.Width = actionsWidth;
        }
        SizeColumns();
        list.SizeChanged += (_, _) => SizeColumns();
    }

    private static void OnPickerLoaded(object sender, RoutedEventArgs args)
    {
        if (!Equals(sender, args.Source)) return;
        if (sender is not ComboBox picker || picker.Tag as string != PickerTag) return;
        picker.DataContextChanged -= OnContextChanged;
        picker.DataContextChanged += OnContextChanged;
        picker.ToolTipOpening -= OnPickerToolTipOpening;
        picker.ToolTipOpening += OnPickerToolTipOpening;
        Bind(picker);
    }

    private static void OnPickerToolTipOpening(object sender, ToolTipEventArgs args)
    {
        if (sender is ComboBox { IsDropDownOpen: true } picker && args.Source is ComboBox source && source == picker)
            args.Handled = true;
    }

    private static TaskLoadout? Row(FrameworkElement element) => element.DataContext is PendingLaunchTask task
        ? Rows.GetValue(task, value => new(value)) : null;

    private static void OnCellLoaded(object sender, RoutedEventArgs args)
    {
        if (!Equals(sender, args.Source) || sender is not Border border) return;
        if (border.Tag as string == ActionsTag)
        {
            if (border.Child == null) new ActionsCell(border);
            return;
        }
        if (border.Tag as string == TimingTag)
        {
            if (border.Child == null) new TimingCell(border);
            return;
        }
        if (border.Tag as string != StateTag) return;
        if (border.Child == null) new StateCell(border);
    }

    private static void OnOptionLoaded(object sender, RoutedEventArgs args)
    {
        if (!Equals(sender, args.Source)) return;
        if (sender is not ComboBoxItem item || OptionPicker(item) == null) return;
        item.ToolTip ??= CreateToolTip();
        ConfigureToolTip(item);
        ToolTipService.SetPlacement(item, PlacementMode.Right);
        item.ToolTipOpening -= OnOptionToolTipOpening;
        item.ToolTipOpening += OnOptionToolTipOpening;
    }

    private static ComboBox? OptionPicker(ComboBoxItem item) =>
        ItemsControl.ItemsControlFromItemContainer(item) is ComboBox picker && picker.Tag as string == PickerTag ? picker : null;

    private static void OnOptionToolTipOpening(object sender, ToolTipEventArgs args)
    {
        if (sender is not ComboBoxItem item || OptionPicker(item) is not { } picker
            || !picker.IsDropDownOpen || Row(picker) is not { } row || item.Content is not Loadout loadout)
        {
            args.Handled = true;
            return;
        }
        if (item.ToolTip is ToolTip tooltip) SetToolTipLines(tooltip, row.Preview(loadout));
    }

    private static void OnContextChanged(object sender, DependencyPropertyChangedEventArgs args) => Bind((ComboBox)sender);
    private static void Bind(ComboBox picker)
    {
        TaskLoadout? row = Row(picker);
        if (row != null && BoundRows.TryGetValue(picker, out var bound) && bound == row) return;
        picker.Visibility = row == null ? Visibility.Collapsed : Visibility.Visible;
        BindStatus(picker, row);
        if (row == null) return;
        BindingOperations.ClearBinding(picker, Selector.SelectedItemProperty);
        picker.ItemsSource = row.Loadouts;
        picker.SelectedItem = row.SelectedLoadout;
        picker.SetBinding(Selector.SelectedItemProperty, new Binding(nameof(TaskLoadout.SelectedLoadout)) { Source = row, Mode = BindingMode.TwoWay });
        picker.SetBinding(UIElement.IsEnabledProperty, new Binding(nameof(TaskLoadout.CanChange)) { Source = row });
    }

    private static void BindStatus(FrameworkElement element, TaskLoadout? row)
    {
        if (row != null && BoundRows.TryGetValue(element, out var bound) && bound == row) return;
        BoundRows.Remove(element);
        if (element.ToolTip is ToolTip previous) previous.IsOpen = false;
        element.ToolTip = null;
        if (row == null) return;
        BoundRows.Add(element, row);
        ToolTip tooltip = CreateToolTip();
        void Refresh(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(TaskLoadout.PreparationStatus)) SetToolTipLines(tooltip, row.PreparationStatus);
        }
        tooltip.Opened += (_, _) =>
        {
            SetToolTipLines(tooltip, row.PreparationStatus);
            row.PropertyChanged += Refresh;
        };
        tooltip.Closed += (_, _) => row.PropertyChanged -= Refresh;
        element.ToolTip = tooltip;
        ConfigureToolTip(element);
    }

    private static ToolTip CreateToolTip()
    {
        return new() { Content = new ScrollViewer { Content = CreateDetails(), MaxHeight = 480, MaxWidth = 460,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
    }

    private static void SetToolTipLines(ToolTip tooltip, IEnumerable<PreparationLine> lines)
    {
        if (tooltip.Content is ScrollViewer { Content: Grid grid }) SetDetails(grid, lines);
    }

    private static Grid CreateDetails()
    {
        Grid grid = new();
        grid.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        return grid;
    }

    private static void SetDetails(Grid grid, IEnumerable<PreparationLine> lines)
    {
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        foreach (PreparationLine line in lines)
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new() { Height = line.Text.Length == 0 ? new GridLength(8) : GridLength.Auto });
            TextBlock text = new() { Text = line.Text, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(text, row);
            if (line.PerUnit == null && line.Completion == null) Grid.SetColumnSpan(text, 3);
            grid.Children.Add(text);
            AddTimeCell(grid, row, 1, line.PerUnit);
            AddTimeCell(grid, row, 2, line.Completion);
        }
    }

    private static void AddTimeCell(Grid grid, int row, int column, string? value)
    {
        if (value == null) return;
        TextBlock time = new() { Text = value, TextAlignment = TextAlignment.Right, Margin = new Thickness(12, 0, 0, 0) };
        Grid.SetRow(time, row);
        Grid.SetColumn(time, column);
        grid.Children.Add(time);
    }

    private static void ConfigureToolTip(FrameworkElement element)
    {
        ToolTipService.SetShowOnDisabled(element, true);
        ToolTipService.SetPlacement(element, PlacementMode.Right);
        ToolTipService.SetInitialShowDelay(element, 300);
        ToolTipService.SetBetweenShowDelay(element, 0);
        ToolTipService.SetShowDuration(element, 60000);
    }

    private static readonly Brush TableBrush = new SolidColorBrush(Color.FromRgb(36, 38, 41));
    private static readonly Brush FieldBrush = new SolidColorBrush(Color.FromRgb(62, 62, 62));

    private class ActionsCell
    {
        private readonly Border host;
        private readonly StackPanel actions = new() { Orientation = Orientation.Horizontal };
        private readonly StackPanel buttons = new() { Orientation = Orientation.Horizontal };
        private readonly ChoicePicker<DeckOrder> orders = new([], selectedIndex: -1);
        private FlightDeckTask? task;
        private bool refreshing;

        internal ActionsCell(Border host)
        {
            this.host = host;
            var picker = orders.Control;
            picker.Name = "DeckOrderPicker";
            picker.MinWidth = 120;
            picker.Background = FieldBrush;
            picker.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(picker);
            actions.Children.Add(buttons);
            picker.MouseEnter += (_, _) => { if (task is LaunchTask && !picker.IsDropDownOpen) Refresh(); };
            picker.SelectionChanged += (_, _) =>
            {
                if (refreshing || !orders.TryGetValue(out var order)) return;
                if (task is PendingLaunchTask p && LaunchStaging.Order(p) != order) LaunchStaging.SetOrder(p, order);
                else if (task is LaunchTask launch) LaunchStaging.OrderParked(launch, order);
            };
            host.Loaded += (_, _) => Bind(host.DataContext as FlightDeckTask);
            host.DataContextChanged += (_, _) => { if (host.IsLoaded) Bind(host.DataContext as FlightDeckTask); };
            host.Unloaded += (_, _) => Bind(null);
            Bind(host.DataContext as FlightDeckTask);
        }

        private void Bind(FlightDeckTask? next)
        {
            if (task != null)
            {
                task.Commands.CollectionChanged -= CommandsChanged;
                task._stateMachine.OnStateChanged -= StateChanged;
            }
            task = next;
            if (task != null)
            {
                task.Commands.CollectionChanged += CommandsChanged;
                task._stateMachine.OnStateChanged += StateChanged;
            }
            Refresh();
        }

        private void CommandsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) => Refresh();
        private void StateChanged(object? sender, OnStateChangedEventArgs args) => Refresh();

        private static string Label(DeckOrder order) => order == DeckOrder.FlightDeck ? "Flight Deck" : order.ToString();

        private void Refresh()
        {
            if (task == null) return;
            bool pending = task is PendingLaunchTask && task._flightDeck._baseObject is Vessel &&
                task._flightDeck._baseObject.AcceptsOrdersFromPlayer;
            bool parked = task is LaunchTask l && LaunchStaging.Held(l);
            if (!pending && !parked)
            {
                if (host.Child is ContentControl original) original.Content = task;
                else host.Child = new ContentControl { Content = task, ContentTemplate = host.TryFindResource(ActionsTag) as DataTemplate };
                return;
            }
            refreshing = true;
            try
            {
                if (host.Child != actions) host.Child = actions;
                DeckOrder current = pending ? LaunchStaging.Order((PendingLaunchTask)task) : DeckOrder.FlightDeck;
                DeckOrder[] choices = pending ? [DeckOrder.Launch, DeckOrder.Preparation, DeckOrder.FlightDeck, DeckOrder.Storage]
                    : LaunchStaging.CanStoreGroup((LaunchTask)task) ? [DeckOrder.Launch, DeckOrder.FlightDeck, DeckOrder.Storage]
                    : [DeckOrder.Launch, DeckOrder.FlightDeck];
                orders.Replace(choices, Label, Array.IndexOf(choices, current), preserveSelection: false);
                buttons.Children.Clear();
                foreach (var cmd in task.Commands)
                {
                    if (LaunchStaging.IsLaunchCommand(cmd) || Equals(cmd.Label, Singleton<LanguageResourceHandler>.Instance.getText("Windows", "Abort"))
                        || Equals(cmd.Label, "Cancel Abort")) continue;
                    buttons.Children.Add(new Button { Content = cmd.Label, Command = cmd.Command, ToolTip = cmd.ToolTip });
                }
            }
            finally { refreshing = false; }
        }
    }

    private class StateCell
    {
        private ListViewItem? container;
        private readonly TextBlock count = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly Button add = ResizeButton("DeckBatchAdd", "+", "Add an aircraft");
        private readonly Button remove = ResizeButton("DeckBatchRemove", "−", "Remove the last aircraft");
        private readonly Panel size;
        private readonly TextBlock label = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 220,
            VerticalAlignment = VerticalAlignment.Center };
        private FlightDeckTask? task;
        private TaskLoadout? row;

        internal StateCell(Border host)
        {
            Grid layout = new();
            layout.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(label, 1);
            size = NativeUi.Stepper(count, remove, add, compact: true);
            size.Margin = new Thickness(0, 0, 5, 0);
            size.VerticalAlignment = VerticalAlignment.Center;
            layout.Children.Add(size);
            layout.Children.Add(label);
            add.Click += (_, _) => { row?.AddAircraft(); Refresh(); };
            remove.Click += (_, _) => { row?.RemoveAircraft(); Refresh(); };
            size.MouseEnter += (_, _) => Refresh();
            host.Child = layout;
            host.Loaded += (_, _) => Bind(host, host.DataContext as FlightDeckTask);
            host.DataContextChanged += (_, _) => { if (host.IsLoaded) Bind(host, host.DataContext as FlightDeckTask); };
            host.Unloaded += (_, _) => Bind(host, null);
            Bind(host, host.DataContext as FlightDeckTask);
        }

        private static Button ResizeButton(string name, string symbol, string tooltip) => new()
        {
            Name = name, Content = symbol, ToolTip = tooltip, Width = 20, Height = 17, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };

        private void Bind(Border host, FlightDeckTask? next)
        {
            if (task != null)
            {
                task.PropertyChanged -= RefreshLabel;
                task._flightDeck.FlightDeckTasks.CollectionChanged -= GroupChanged;
            }
            if (row != null) row.PropertyChanged -= RefreshOptions;
            task = next;
            row = next == null ? null : Row(host);
            if (task != null)
            {
                DependencyObject? parent = host;
                while (parent != null && parent is not ListViewItem) parent = VisualTreeHelper.GetParent(parent);
                container = parent as ListViewItem;
                task.PropertyChanged += RefreshLabel;
                task._flightDeck.FlightDeckTasks.CollectionChanged += GroupChanged;
            }
            if (row != null) row.PropertyChanged += RefreshOptions;
            BindStatus(label, row);
            Refresh();
        }

        private void GroupChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args)
        {
            if (args.Action != System.Collections.Specialized.NotifyCollectionChangedAction.Replace) Refresh();
        }

        private void RefreshOptions(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(TaskLoadout.PreparationStatus)) Refresh();
        }

        private void RefreshLabel(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(FlightDeckTask.FlightDeckTaskLabel) || args.PropertyName == nameof(PendingLaunchTask.LaunchCount)) UpdateLabel();
        }

        private void Refresh()
        {
            size.Visibility = row?.CanResize == true ? Visibility.Visible : Visibility.Collapsed;
            add.IsEnabled = row?.CanAddAircraft == true;
            remove.IsEnabled = row?.CanRemoveAircraft == true;
            UpdateLabel();
        }

        private void UpdateLabel()
        {
            string text = task?.FlightDeckTaskLabel ?? "";
            var group = task == null ? [] : LaunchStaging.Group(task);
            var leader = group.FirstOrDefault(t => t is LaunchTask or ReturnTask or RecoveryTask);
            if (container != null) container.Visibility = leader != null && task != leader ? Visibility.Collapsed : Visibility.Visible;
            if (leader != null && task == leader)
            {
                static string Activity(FlightDeckTask member) => member switch
                {
                    LaunchTask l when LaunchStaging.Held(l) => LaunchStaging.AtDestination(l) ? "In position" :
                        LaunchStaging.OnLift(l) ? "On elevator" : "Staging",
                    PendingLaunchTask p when LaunchStaging.Order(p) == DeckOrder.FlightDeck &&
                        p._stateMachine.CurrentState is HandlePendingLaunchTask => "Waiting for deck space",
                    _ => System.Text.RegularExpressions.Regex.Replace(member.FlightDeckTaskLabel ?? "", @"^\d+x\s+", "")
                };
                label.Text = string.Join("\n", group.GroupBy(Activity).Select(g =>
                    $"{g.Sum(t => t is PendingLaunchTask p ? p.LaunchCount : 1)}x {g.Key}"));
                return;
            }
            count.Text = $"{row?.Count}x";
            string prefix = count.Text + " ";
            label.Text = size.Visibility == Visibility.Visible && !text.Contains('\n')
                && text.StartsWith(prefix, StringComparison.Ordinal) ? text[prefix.Length..] : text;
        }
    }

    private class TimingCell
    {
        private readonly TextBlock summary = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock assigned = new() { Name = "DeckAssignedLoadout", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        private readonly Grid details = CreateDetails();
        private readonly ExpandableDetails disclosure;
        private TaskLoadout? row;

        internal TimingCell(Border host)
        {
            summary.SetBinding(TextBlock.TextProperty, new Binding(nameof(FlightDeckTask.Info)));
            disclosure = new(summary, details, "timing details", 280, expanded =>
            {
                if (row != null) row.TimingExpanded = expanded;
                SetExpanded(expanded);
            });
            disclosure.Content.Margin = new Thickness(4, 3, 4, 2);
            disclosure.Toggle.Name = "DeckTimingDetails";
            ComboBox picker = new() { Tag = PickerTag, Name = "DeckLoadoutPicker", Background = FieldBrush, Foreground = NativeUi.TextBrush, DisplayMemberPath = "DisplayName",
                Margin = new Thickness(4, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center };
            Grid loadout = new();
            loadout.Children.Add(picker);
            loadout.Children.Add(assigned);
            host.Child = new TimingLayout(loadout, summary, disclosure.Content, disclosure.Toggle);
            void RefreshTask()
            {
                assigned.Text = host.DataContext is FlightDeckTask { Vehicle: { } unit } task
                    && unit._obp._loadoutVariant is { Length: > 0 } name
                    ? task.VehicleType?.Loadouts.FirstOrDefault(item => item.Name == name)?.DisplayName ?? name : "";
                assigned.Visibility = assigned.Text.Length > 0 && host.DataContext is not PendingLaunchTask
                    ? Visibility.Visible : Visibility.Collapsed;
                Bind(Row(host));
            }
            host.Loaded += (_, _) => RefreshTask();
            host.DataContextChanged += (_, _) => { if (host.IsLoaded) RefreshTask(); };
            host.Unloaded += (_, _) => Bind(null);
            RefreshTask();
        }

        private void Bind(TaskLoadout? next)
        {
            if (ReferenceEquals(row, next) && next != null) return;
            if (row != null) row.PropertyChanged -= Refresh;
            row = next;
            if (row != null) row.PropertyChanged += Refresh;
            UpdateAvailability();
        }

        private void UpdateAvailability()
        {
            bool available = row?.CanShowTiming == true;
            bool expanded = available && row?.TimingExpanded == true;
            disclosure.SetState(available, expanded);
            SetExpanded(expanded);
        }

        private void SetExpanded(bool expanded)
        {
            BindStatus(summary, expanded || row?.CanShowTiming != true ? null : row);
            SetDetails(details, expanded && row != null ? row.PreparationStatus : []);
        }

        private void Refresh(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName != nameof(TaskLoadout.PreparationStatus) || row == null) return;
            if ((disclosure.Toggle.Visibility == Visibility.Visible) != row.CanShowTiming) UpdateAvailability();
            else if (disclosure.IsExpanded) SetDetails(details, row.PreparationStatus);
        }
    }

    private class TimingLayout : Panel
    {
        private readonly Grid picker;
        private readonly TextBlock summary;
        private readonly ScrollViewer details;
        private readonly ToggleButton toggle;

        internal TimingLayout(Grid picker, TextBlock summary, ScrollViewer details, ToggleButton toggle)
        {
            this.picker = picker;
            this.summary = summary;
            this.details = details;
            this.toggle = toggle;
            Children.Add(picker);
            Children.Add(summary);
            Children.Add(details);
            Children.Add(toggle);
        }

        protected override Size MeasureOverride(Size available)
        {
            picker.Measure(new(LoadoutWidth, available.Height));
            summary.Measure(new(float.PositiveInfinity, available.Height));
            toggle.Measure(available);
            bool expanded = toggle.IsChecked == true;
            // The collapsed Loadout and ETA determine the width in both states.
            float width = Math.Min(LoadoutWidth + Math.Max(summary.DesiredSize.Width, toggle.DesiredSize.Width), available.Width);
            float height = Math.Max(picker.DesiredSize.Height, toggle.DesiredSize.Height);
            if (expanded)
            {
                details.Measure(new(width, Math.Max(0, available.Height - height)));
                height += details.DesiredSize.Height;
            }
            else
            {
                summary.Measure(new(Math.Max(0, width - LoadoutWidth - toggle.DesiredSize.Width), available.Height));
                height = Math.Max(height, summary.DesiredSize.Height);
            }
            return new(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            bool expanded = toggle.IsChecked == true;
            float pickerWidth = Math.Min(LoadoutWidth, finalSize.Width);
            float toggleX = Math.Max(pickerWidth, finalSize.Width - toggle.DesiredSize.Width);
            float headerHeight = expanded ? Math.Max(picker.DesiredSize.Height, toggle.DesiredSize.Height) : finalSize.Height;
            picker.Arrange(new(0, 0, pickerWidth, headerHeight));
            toggle.Arrange(new(toggleX, (headerHeight - toggle.DesiredSize.Height) / 2, toggle.DesiredSize.Width, toggle.DesiredSize.Height));
            if (expanded)
                details.Arrange(new(0, headerHeight, finalSize.Width, Math.Max(0, finalSize.Height - headerHeight)));
            else
                summary.Arrange(new(pickerWidth, 0, toggleX - pickerWidth, headerHeight));
            return finalSize;
        }
    }
}
