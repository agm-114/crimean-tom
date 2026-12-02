using System.Runtime.CompilerServices;
using HarmonyLib;
using Noesis;
using SeaPower;
using UI;

namespace DeckTweaks;

[HarmonyPatch]
internal class DeckAccess
{
    private enum Idle { Default, Raised, Lowered }
    private class Rule
    {
        internal bool Closed, AllowHeloLift, ManageIdle;
        internal Idle IdlePose;
        internal bool OriginalLowered;
        internal ObjectCodeAnimation? Moving;
    }
    private class Target(string name, FlightDeckPoint? point, RecoveryParking.Stand? stand)
    {
        public string Name { get; } = name;
        public FlightDeckPoint? Point { get; } = point;
        public RecoveryParking.Stand? Stand { get; } = stand;
    }
    private static readonly ConditionalWeakTable<FlightDeckPoint, Rule> rules = new();
    private static Rule RuleFor(FlightDeckPoint point) => rules.GetValue(point, p => new() { OriginalLowered = p is Elevator { _startsLowered: true } });
    internal static bool AllowHeloLift(Elevator lift, VehicleType type) => type == VehicleType.Helicopter &&
        rules.TryGetValue(lift, out var rule) && rule.AllowHeloLift && !rule.Closed;
    internal static bool Closed(FlightDeckPoint point) => rules.TryGetValue(point, out var rule) && (rule.Closed || rule.Moving != null);

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeckPoint), nameof(FlightDeckPoint.CheckSupport))]
    private static void CheckPoint(FlightDeckPoint __instance, ref bool __result) => __result &= !Closed(__instance);

    [HarmonyPostfix, HarmonyPatch(typeof(FlightDeck), nameof(FlightDeck.OnFixedUpdate))]
    private static void RestLifts(FlightDeck __instance)
    {
        foreach (var lift in __instance._elevators)
        {
            if (!rules.TryGetValue(lift, out var rule) || !rule.ManageIdle) continue;
            if (rule.Moving is { } animation)
            {
                animation.update();
                if (!animation.isPlaying()) { lift._isLowered = lift._startsLowered; rule.Moving = null; }
                continue;
            }
            bool lower = rule.IdlePose == Idle.Default ? rule.OriginalLowered : rule.IdlePose == Idle.Lowered;
            if (lower == lift._startsLowered && lower == lift._isLowered || lift._forceRecoveryInProgress || lift.IsOccupied ||
                lift._incomingObjects.Count != 0 || lift._moveDownAnimation?.isPlaying() == true || lift._moveUpAnimation?.isPlaying() == true ||
                __instance.FlightDeckTasks.Any(t => t._elevator == lift && !(t is LaunchTask l && LaunchStaging.AtDestination(l)))) continue;
            lift._startsLowered = lower;
            if (lift._isLowered == lower) continue;
            rule.Moving = lower ? lift._moveDownAnimation : lift._moveUpAnimation;
            if (rule.Moving != null) rule.Moving.playAnim();
            else lift._isLowered = lower;
        }
    }

    private readonly ChoicePicker<Target> points = new([]);
    private readonly CheckBox enabled = new() { Content = "Open" };
    private readonly CheckBox helos = new() { Content = "Allow helo staging", ToolTip = "Allow a helicopter to use this elevator even when its parking stands use another lift." };
    private readonly TextBlock idleLabel = new() { Text = "Idle pose", Margin = new Thickness(8,0,4,0), VerticalAlignment = VerticalAlignment.Center };
    private readonly ChoicePicker<Idle> idle = new([("Default", Idle.Default), ("Raised", Idle.Raised), ("Lowered", Idle.Lowered)]);
    internal StackPanel Panel { get; } = new() { Orientation = Orientation.Horizontal };
    private FlightDeck? deck;
    private Target[] targets = [];
    private bool refreshing;

    internal DeckAccess(Action redraw)
    {
        Panel.Children.Add(new TextBlock { Text = "Deck access", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) });
        Panel.Children.Add(points.Control);
        Panel.Children.Add(enabled);
        Panel.Children.Add(helos);
        Panel.Children.Add(idleLabel);
        Panel.Children.Add(idle.Control);
        points.Control.SelectionChanged += (_, _) => Refresh();
        enabled.Click += (_, _) =>
        {
            if (!points.TryGetValue(out var t)) return;
            if (t.Point != null) RuleFor(t.Point).Closed = enabled.IsChecked != true;
            if (t.Stand != null) t.Stand.Closed = enabled.IsChecked != true;
            redraw();
        };
        helos.Click += (_, _) =>
        {
            if (points.TryGetValue(out var t) && t.Point is Elevator lift) RuleFor(lift).AllowHeloLift = helos.IsChecked == true;
        };
        idle.Control.SelectionChanged += (_, _) =>
        {
            if (refreshing || !points.TryGetValue(out var t) || t.Point is not Elevator lift || !idle.TryGetValue(out var pose)) return;
            var rule = RuleFor(lift);
            rule.ManageIdle = true;
            rule.IdlePose = pose;
        };
    }

    internal void Bind(FlightDeck next)
    {
        if (deck == next) return;
        deck = next;
        Panel.Visibility = RecoveryParking.Enabled(next) ? Visibility.Visible : Visibility.Collapsed;
        targets = [.. next._flightDeckPoints.Where(p => p is LaunchPoint or RecoveryPoint or Elevator).Select(p => new Target(p._sectionName, p, null)),
            .. RecoveryParking.Stands(next).Select(s => new Target(s.Name, null, s))];
        points.Replace(targets, t => t.Name);
        Refresh();
    }

    internal void Select(string name)
    {
        int i = Array.FindIndex(targets, t => t.Name == name);
        if (i >= 0) points.Control.SelectedIndex = i;
    }

    private void Refresh()
    {
        if (!points.TryGetValue(out var t)) return;
        var rule = t.Point != null && rules.TryGetValue(t.Point, out var r) ? r : null;
        enabled.Content = t.Point is LaunchPoint ? "Allow launches" : t.Point is RecoveryPoint ? "Allow landings" : "Open";
        enabled.IsChecked = !(t.Stand?.Closed ?? rule?.Closed ?? false);
        helos.Visibility = idleLabel.Visibility = idle.Control.Visibility = t.Point is Elevator ? Visibility.Visible : Visibility.Collapsed;
        helos.IsChecked = rule?.AllowHeloLift == true;
        refreshing = true;
        idle.Control.SelectedIndex = (int)(rule?.IdlePose ?? Idle.Default);
        refreshing = false;
    }
}
