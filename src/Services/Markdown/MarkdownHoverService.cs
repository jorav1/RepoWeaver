using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using AvaloniaEdit;
using RepoWeaver.Models;
using RepoWeaver.SyntaxHighlighting;
using RepoWeaver.Views.Controls;

namespace RepoWeaver.Services.Hover;

public sealed class MarkdownHoverService : IMarkdownHoverService, IDisposable
{
    private readonly TextEditor _editor;
    private Dictionary<string, PromptVariableDefinitionModel> _variablesDict = new();
    private readonly Popup _popup;
    private readonly VariableHoverPopup _hoverContent;
    private readonly DispatcherTimer _timer;
    private readonly Panel? _hostPanel;
    private readonly VariableSpanCache _cache;
    private const double MinMovementThreshold = 2.0;

    public MarkdownHoverService(TextEditor editor, Control parent, VariableSpanCache cache)
    {
        _editor = editor;
        _cache = cache;
        _hoverContent = new VariableHoverPopup();
        _popup = new Popup
        {
            Placement = PlacementMode.Pointer,
            IsLightDismissEnabled = false,
            PlacementTarget = _editor,
            IsVisible = false,
            Child = _hoverContent,
        };

        _hostPanel = parent as Panel;
        if (_hostPanel == null && _editor.Parent is Panel editorParent)
        {
            _hostPanel = editorParent;
        }

        _hostPanel?.Children.Add(_popup);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += OnTimerTick;

        _editor.PointerMoved += OnMouseMove;
        _editor.PointerExited += OnMouseLeave;
        _editor.PointerEntered += OnMouseEnter;
        _editor.LostFocus += OnLostFocus;
        _editor.PointerPressed += OnPointerPressed;
        _editor.KeyDown += OnKeyDown;
        _editor.ScrollGestureInertiaStarting += OnScrollChanged;
    }

    public void Dispose()
    {
        _timer.Stop();
        _editor.PointerMoved -= OnMouseMove;
        _editor.PointerExited -= OnMouseLeave;
        _editor.PointerEntered -= OnMouseEnter;
        _editor.LostFocus -= OnLostFocus;
        _editor.PointerPressed -= OnPointerPressed;
        _editor.KeyDown -= OnKeyDown;
        _editor.ScrollGestureInertiaStarting -= OnScrollChanged;
        if (!_popup.IsOpen)
        {
            _hostPanel?.Children.Remove(_popup);
        }
    }

    public void Initialize(TextEditor editor, IEnumerable<PromptVariableDefinitionModel> variables)
    {
        UpdateVariables(variables);
    }

    public void UpdateVariables(IEnumerable<PromptVariableDefinitionModel> variables)
    {
        // Names are compared case-insensitively throughout (hover hit-testing and variable lookup),
        // so the dictionary must be too. First match wins — a saved definition beats an
        // auto-discovered duplicate of the same name.
        var dict = new Dictionary<string, PromptVariableDefinitionModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in variables)
        {
            if (!dict.TryAdd(v.Name, v))
                continue;
        }

        _variablesDict = dict;
    }

    private void OnMouseMove(object? sender, PointerEventArgs e)
    {
        var offset = GetOffsetAtPoint(e);
        if (offset < 0)
        {
            // pointer is over empty space or margin — schedule close.
            if (_popup.IsOpen)
            {
                _timer.Stop();
                _timer.Start();
            }

            return;
        }

        var variableSpan = _cache.FindByOffset(offset);
        if (variableSpan != null)
        {
            // Pointer is over a valid span — idempotent open/update, cancels any pending close.
            ApplyVariable(variableSpan.Name);
            _timer.Stop();
        }
        else
        {
            if (_popup.IsOpen)
            {
                _timer.Stop();
                _timer.Start();
            }
        }
    }

    private int GetOffsetAtPoint(PointerEventArgs e)
    {
        var textView = _editor.TextArea.TextView;
        // Pointer coords are relative to the scrolled view origin, but TextView layout is unscrolled
        // content space — add the scroll offset back. Without it hovers resolve too high in the doc and
        // only work while the document top is visible.
        var pointInTextView = e.GetPosition(textView) + textView.ScrollOffset;

        var position = textView.GetPosition(pointInTextView);
        if (position == null)
            return -1;

        return _editor.Document.GetOffset(position.Value.Location);
    }

    private void ApplyVariable(string variableName)
    {
        if (!_variablesDict.TryGetValue(variableName, out var model))
        {
            Debug.WriteLine($"MarkdownHoverService: no definition for variable '{variableName}' — popup not shown.");
            return;
        }

        _hoverContent.DataContext = model;
        // Idempotent open-or-update in one place; the dict is IgnoreCase, so this matches hit-testing exactly.
        _popup.IsOpen = true;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        HidePopup();
    }

    private void OnMouseLeave(object? sender, EventArgs e)
    {
        _timer.Stop();
        _timer.Start();
    }

    private void OnLostFocus(object? sender, EventArgs e)
    {
        HidePopup();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HidePopup();
        }
    }

    private void OnMouseEnter(object? sender, PointerEventArgs e)
    {
        _timer.Stop();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        HidePopup();
    }

    private void OnScrollChanged(object? sender, ScrollGestureInertiaStartingEventArgs e)
    {
        HidePopup();
    }

    private void HidePopup()
    {
        _timer.Stop();
        _popup.IsOpen = false;
    }
}
