using System;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Input;

namespace app.Views;

// A single replacement keeps a multi-line operation in one undo step.
internal record TextEdit(int Offset, int Length, string Value, int SelectionStart, int SelectionLength);

internal static class EditorShortcuts
{
    public static Key Shortcut(KeyEventArgs e)
    {
        var modifiers = e.KeyModifiers & ~KeyModifiers.Shift;
        if (modifiers is not (KeyModifiers.Meta or KeyModifiers.Control)) return Key.None;
        // Keep punctuation and Cyrillic keyboard layouts usable.
        return e.PhysicalKey switch
        {
            PhysicalKey.Slash => Key.OemQuestion,
            >= PhysicalKey.Digit1 and <= PhysicalKey.Digit9 => Key.D1 + (e.PhysicalKey - PhysicalKey.Digit1),
            >= PhysicalKey.A and <= PhysicalKey.Z when e.Key is not (>= Key.A and <= Key.Z)
                => Key.A + (e.PhysicalKey - PhysicalKey.A),
            _ => e.Key
        };
    }

    public static TextEdit? Markdown(Key key, bool shift, string text, int start, int length)
    {
        if (key == Key.K && shift)
        {
            // Fences must begin on separate lines, even for a partial selection.
            var newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var (first, end) = LineRange(text, start, length);
            start = first;
            length = end - first;
            return Wrap("```" + newline, newline + "```");
        }
        return (key, shift) switch
        {
            (Key.B, false) => Wrap("**"),
            (Key.I, false) => Wrap("*"),
            (Key.X, true) => Wrap("~~"),
            (Key.E, false) => Wrap("`"),
            (Key.K, false) => new TextEdit(start, length, "[" + text.Substring(start, length) + "](https://)",
                length == 0 ? start + 1 : start + length + 3, length == 0 ? 0 : 8),
            (>= Key.D1 and <= Key.D6, false) => Prefix(text, start, length, new string('#', key - Key.D1 + 1) + " "),
            (Key.D7, true) => Prefix(text, start, length, "1. "),
            (Key.D8, true) => Prefix(text, start, length, "- "),
            (Key.D9, true) => Prefix(text, start, length, "> "),
            _ => null
        };

        TextEdit Wrap(string left, string? right = null)
        {
            right ??= left;
            var selected = text.Substring(start, length);
            var pair = left.Length + right.Length;
            bool IsBold(int offset) => left == "*" && offset >= 2 && text[offset - 2] == '*'
                && (offset < 3 || text[offset - 3] != '*');
            if (start >= left.Length && text.AsSpan(0, start).EndsWith(left)
                && text.AsSpan(start + length).StartsWith(right) && !IsBold(start))
                return new(start - left.Length, length + pair, selected, start - left.Length, length);
            if (length >= pair && selected.StartsWith(left, StringComparison.Ordinal)
                && selected.EndsWith(right, StringComparison.Ordinal) && !(left == "*" && selected.Length > 2
                    && selected.StartsWith("**") && !selected.StartsWith("***")))
                return new(start, length, selected[left.Length..^right.Length], start, length - pair);
            return new(start, length, left + selected + right, start + left.Length, length);
        }
    }

    private static (int First, int End) LineRange(string text, int start, int length)
    {
        int first = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
        int last = start + length;
        if (length > 0 && text[last - 1] == '\n') last--;
        int end = text.IndexOf('\n', last);
        if (end < 0) end = text.Length;
        if (end > first && text[end - 1] == '\r') end--;
        return (first, end);
    }

    public static TextEdit Prefix(string text, int start, int length, string marker, bool comment = false)
    {
        var (first, end) = LineRange(text, start, length);
        var lines = text[first..end].Split('\n');
        var pattern = marker switch
        {
            "1. " => @"^\d+\. ",
            "- " => @"^[-*+] ",
            _ => "^" + Regex.Escape(marker)
        };
        var regex = new Regex(pattern);
        var remove = lines.Any(line => !string.IsNullOrWhiteSpace(line)) && lines.All(line =>
            string.IsNullOrWhiteSpace(line) || regex.IsMatch(line.TrimStart(' ', '\t')));
        var number = 1;
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var content = line.TrimStart(' ', '\t');
            if (lines.Length > 1 && string.IsNullOrWhiteSpace(content)) continue;
            var indent = line[..(line.Length - content.Length)];
            if (remove)
                lines[i] = indent + regex.Replace(content, "");
            else
            {
                if (!comment && marker.StartsWith('#')) content = Regex.Replace(content, @"^#{1,6} ", "");
                if (marker is "1. " or "- ") content = Regex.Replace(content, @"^(?:\d+\.|[-*+]) ", "");
                lines[i] = indent + (marker == "1. " ? $"{number++}. " : marker) + content;
            }
        }
        var result = string.Join("\n", lines);
        var delta = result.Length - (end - first);
        return length == 0
            ? new(first, end - first, result, Math.Max(first, start + delta), 0)
            : new(first, end - first, result, first, result.TrimEnd('\r').Length);
    }
}
