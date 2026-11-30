using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using AvaloniaEdit;
using Xunit;

namespace RepoWeaver.Tests;

public class TextViewGeometryProbeTests
{
    private readonly ITestOutputHelper _output;

    public TextViewGeometryProbeTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [AvaloniaFact]
    public void Probe()
    {
        var editor = new TextEditor();
        editor.Text = "0123456789abc"; // 13 chars, offsets 0..12
        var parent = new Panel();
        parent.Children.Add(editor);
        editor.Measure(new Size(1000, 1000));
        editor.Arrange(new Rect(0, 0, 1000, 1000));
        editor.UpdateLayout();

        var tv = editor.TextArea.TextView;
        tv.Measure(new Size(1000, 500));
        tv.Arrange(new Rect(0, 0, 1000, 500));
        editor.UpdateLayout();

        int OffsetAt(Point p)
        {
            var pos = tv.GetPosition(p);
            return pos == null ? -1 : editor.Document.GetOffset(pos.Value.Location);
        }

        foreach (var P in new[] { new Point(84, 0), new Point(100, 5), new Point(200, 10) })
        {
            var e = new PointerEventArgs(null, null, null, null, P, 0, PointerPointProperties.None, KeyModifiers.None);
            _output.WriteLine($"event@{P}: GetPosition(tv)={e.GetPosition(tv)}, offset={OffsetAt(e.GetPosition(tv))}");
        }

        // Try passing tv as the ctor's visual param
        var e2 = new PointerEventArgs(null, null, null, tv, new Point(84, 0), 0, PointerPointProperties.None, KeyModifiers.None);
        _output.WriteLine($"event@tv-visual: GetPosition(tv)={e2.GetPosition(tv)}, offset={OffsetAt(e2.GetPosition(tv))}");

        // What does the event expose directly?
        var e3 = new PointerEventArgs(null, null, null, null, new Point(84, 0), 0, PointerPointProperties.None, KeyModifiers.None);
        _output.WriteLine($"e3 GetPosition(editor)={e3.GetPosition(editor)}");
    }
}
