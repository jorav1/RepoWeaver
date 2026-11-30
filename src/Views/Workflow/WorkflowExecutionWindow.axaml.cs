using System;
using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Interactivity;
using RepoWeaver.ViewModels;

namespace RepoWeaver.Views;

public partial class WorkflowExecutionWindow : Window
{
    public WorkflowExecutionWindow()
    {
        InitializeComponent();

        // Close is terminal (decision Q1): cancel-if-running + unregister the session. The VM owns that dispose path —
        // double-dispose can't happen because only this handler disposes it.
        Closed += (_, _) => ((IDisposable?)DataContext)?.Dispose();

        // Autoscroll wiring needs DataContext + StreamScroll, both set after construction — defer to Loaded.
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not WorkflowExecutionViewModel vm) return;

        // New blocks pin the stream to the bottom while autoscroll is on...
        vm.Stream.Entries.CollectionChanged += (_, args) =>
        {
            if (args.Action == NotifyCollectionChangedAction.Add && args.NewItems != null)
                foreach (var item in args.NewItems)
                    if (item is AgentStreamEntry added)
                        WatchEntryGrowth(added, vm);   // ...and so does live body growth inside a block. Entries are append-only — no unhook needed.
            ScrollToBottomIfEnabled(vm);
        };

        foreach (var entry in vm.Stream.Entries)   // entries present before load still pin correctly.
            WatchEntryGrowth(entry, vm);

        // User scrolling up turns autoscroll off; returning to the bottom turns it back on.
        StreamScroll.AddHandler(ScrollViewer.ScrollChangedEvent, OnStreamScrolled);
    }

    private void WatchEntryGrowth(AgentStreamEntry entry, WorkflowExecutionViewModel vm) =>
        entry.PropertyChanged += (_, _) => ScrollToBottomIfEnabled(vm);

    private void ScrollToBottomIfEnabled(WorkflowExecutionViewModel vm)
    {
        if (vm.EnableAutoScroll)
            StreamScroll.ScrollToEnd();
    }

    private void OnStreamScrolled(object? sender, ScrollChangedEventArgs e)
    {
        var vm = DataContext as WorkflowExecutionViewModel;
        if (vm is null) return;

        // At the bottom when the offset has reached (or passed) the max scrollable extent. Epsilon for layout rounding.
        double maxOffset = StreamScroll.Extent.Height - StreamScroll.Viewport.Height;
        bool atBottom = StreamScroll.Offset.Y >= maxOffset - 4;
        vm.EnableAutoScroll = atBottom;
    }
}
