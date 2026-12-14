using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AvaloniaEdit.Highlighting;
using RepoWeaver.Services.Hover;
using RepoWeaver.SyntaxHighlighting;
using RepoWeaver.ViewModels;

namespace RepoWeaver.Views.Controls;

public partial class MarkdownEditorView : UserControl
{
    public static readonly StyledProperty<bool> ShowVariablePaneProperty =
        AvaloniaProperty.Register<MarkdownEditorView, bool>(nameof(ShowVariablePane), true);

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<MarkdownEditorView, bool>(nameof(IsReadOnly), false);

    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public bool ShowVariablePane
    {
        get => GetValue(ShowVariablePaneProperty);
        set => SetValue(ShowVariablePaneProperty, value);
    }    private MarkdownHoverService? _hoverService;
    private MarkdownHighlighter? _highlighter;
    private RepoWeaver.Services.Hover.VariableSpanCache _variableSpanCache = new();

    public MarkdownEditorView()
    {
        InitializeComponent();
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        var editor = this.FindControl<AvaloniaEdit.TextEditor>("Editor");
        if (editor != null)
        {
            // Initialize syntax highlighting
            try
            {
                editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition("Markdown");
            }
            catch
            {
                // Fallback if Markdown is not available
            }

            // Register the editor with the ViewModel
            if (DataContext is MarkdownEditorViewModel viewModel)
            {
                viewModel.SetEditor(editor);

                // Attach the per-view markdown highlighter — colorizing always; variable
                // span scanning only when this view has variables (Knowledge Base does not).
                _highlighter = new MarkdownHighlighter();
                if (viewModel.EnableVariableHighlighting)
                    _highlighter.Attach(editor, _variableSpanCache);
                else
                    _highlighter.Attach(editor);

                // Initialize Hover Service
                if (viewModel.EnableVariableHighlighting)
                {
                    _hoverService = new MarkdownHoverService(editor, this, _variableSpanCache);
                    _hoverService.Initialize(editor, viewModel.Variables);
                }

                // Listen for variable changes in ViewModel to update the service
                viewModel.Variables.CollectionChanged += (s, args) =>
                {
                    if (viewModel.EnableVariableHighlighting)
                    {
                        _hoverService?.UpdateVariables(viewModel.Variables);
                    }
                };

                // Sync Editor -> ViewModel
                editor.TextChanged += (s, args) =>
                {
                    if (viewModel.Text != editor.Text)
                    {
                        viewModel.Text = editor.Text;
                        viewModel.MarkAsDirty();
                    }
                    _highlighter?.Rescan();
                };

                // Sync SearchBox -> ViewModel for immediate update on typing
                var searchBox = this.FindControl<TextBox>("SearchBox");
                if (searchBox != null)
                {
                    searchBox.TextChanged += (s, e) => { viewModel.SearchText = searchBox?.Text ?? string.Empty; };
                }

                // Sync ViewModel -> Editor
                viewModel.PropertyChanged += (s, args) =>
                {
                    if (args.PropertyName == nameof(MarkdownEditorViewModel.Text))
                    {
                        if (editor.Text != viewModel.Text)
                        {
                            editor.Text = viewModel.Text;
                            // Ensure the editor's content is re-scanned for highlighting and variables immediately upon loading new text programmatically.
                            _highlighter?.Rescan();
                        }
                    }
                };
            }
        }
    }
    protected override void OnUnloaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnUnloaded(e);

        // Unhook editor/timer state so a torn-down view can't keep firing and pinning its VM.
        _hoverService?.Dispose();
        _hoverService = null;
        _highlighter?.Dispose();
        _highlighter = null;
    }
}