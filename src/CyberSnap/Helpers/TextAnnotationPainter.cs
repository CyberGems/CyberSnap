using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;
using CyberSnap.Capture;
using CyberSnap.Models;
using CyberSnap.Services;
using CyberSnap.UI;

namespace CyberSnap.Helpers;

/// <summary>
/// Shared measure/paint/caret logic for text annotations in Capture and Editor.
/// Uses <see cref="GraphicsUnit.Pixel"/> so both surfaces render the same size.
/// </summary>
public static class TextAnnotationPainter
{
    private static readonly SolidBrush ShadowBrush1 = new(Color.FromArgb(50, UiChrome.OverlayBlack));
    private static readonly SolidBrush ShadowBrush2 = new(Color.FromArgb(25, UiChrome.OverlayBlack));
    private static readonly SolidBrush StrokeBrush = new(Color.FromArgb(90, UiChrome.OverlayBlack));
    private static readonly SolidBrush BgShadowBrush = new(Color.FromArgb(55, UiChrome.OverlayBlack));
    private static readonly Pen BgStrokePen = new(Color.FromArgb(60, UiChrome.OverlayBlack), 1.25f);
    private static readonly Dictionary<(string, float, FontStyle), Font> FontCache = new();
    private const int FontCacheLimit = 256;

    public static string PlaceholderText =>
        LocalizationService.Translate("Type here...");

    public static Font GetFont(string family, float sizePx, bool bold, bool italic)
    {
        var style = FontStyle.Regular;
        if (bold) style |= FontStyle.Bold;
        if (italic) style |= FontStyle.Italic;
        sizePx = Math.Max(8f, sizePx);
        var key = (family, sizePx, style);
        if (FontCache.TryGetValue(key, out var cached))
            return cached;

        Font font;
        try { font = new Font(family, sizePx, style, GraphicsUnit.Pixel); }
        catch
        {
            font = new Font(FontFamily.GenericSansSerif, sizePx, style, GraphicsUnit.Pixel);
        }
        if (FontCache.Count >= FontCacheLimit)
        {
            foreach (var cachedFont in FontCache.Values)
                cachedFont.Dispose();
            FontCache.Clear();
        }
        FontCache[key] = font;
        return font;
    }

    public static string NormalizeNewlines(string? text) =>
        (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>Layout lines with optional hard wraps at maxWidth (0 = no wrap).</summary>
    public static List<string> LayoutLines(string text, Font font, float maxWidth) =>
        LayoutLineRanges(text, font, maxWidth).ConvertAll(line => line.Text);

    /// <summary>
    /// Lays out text into visual lines and returns each line with its exact [Start, End)
    /// character span in <see cref="NormalizeNewlines(string)"/> form. Long words/URLs and
    /// CJK runs without spaces break by cluster, and skipped wrap spaces stay in the gaps
    /// between ranges so caret and hit-test mapping stay exact.
    /// </summary>
    public static List<(string Text, int Start, int End)> LayoutLineRanges(string text, Font font, float maxWidth)
    {
        text = NormalizeNewlines(text);
        if (text.Length == 0)
            return new List<(string Text, int Start, int End)> { ("", 0, 0) };

        var raw = text.Split('\n');
        var result = new List<(string Text, int Start, int End)>();
        if (maxWidth <= 0)
        {
            int offset = 0;
            foreach (var paragraph in raw)
            {
                result.Add((paragraph, offset, offset + paragraph.Length));
                offset += paragraph.Length + 1;
            }
            return result;
        }

        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        int paragraphOffset = 0;
        foreach (var paragraph in raw)
        {
            if (paragraph.Length > 0)
                AppendWrappedParagraph(paragraph, paragraphOffset, font, maxWidth, g, result);
            else
                result.Add(("", paragraphOffset, paragraphOffset));
            paragraphOffset += paragraph.Length + 1;
        }
        return result;
    }

    private readonly record struct TextToken(int Start, int End, bool IsSpace);

    private static float MeasureLineWidth(Graphics g, string text, Font font) =>
        g.MeasureString(text.Length > 0 ? text : " ", font).Width;

    private static void AppendWrappedParagraph(
        string paragraph, int baseOffset, Font font, float maxWidth, Graphics g,
        List<(string Text, int Start, int End)> result)
    {
        var tokens = new List<TextToken>();
        int i = 0;
        while (i < paragraph.Length)
        {
            int len = ClusterLength(paragraph, i);
            if (char.IsWhiteSpace(paragraph[i]))
            {
                int wsStart = i;
                i += len;
                while (i < paragraph.Length && char.IsWhiteSpace(paragraph[i]))
                    i += ClusterLength(paragraph, i);
                tokens.Add(new TextToken(wsStart, i, IsSpace: true));
            }
            else if (IsCjkCluster(paragraph, i))
            {
                tokens.Add(new TextToken(i, i + len, IsSpace: false));
                i += len;
            }
            else
            {
                int wordStart = i;
                i += len;
                while (i < paragraph.Length)
                {
                    if (char.IsWhiteSpace(paragraph[i]) || IsCjkCluster(paragraph, i))
                        break;
                    i += ClusterLength(paragraph, i);
                }
                tokens.Add(new TextToken(wordStart, i, IsSpace: false));
            }
        }

        bool lineOpen = false;
        int lineStart = 0, lineEnd = 0;

        void FlushLine()
        {
            if (!lineOpen) return;
            result.Add((paragraph.Substring(lineStart, lineEnd - lineStart),
                baseOffset + lineStart, baseOffset + lineEnd));
            lineOpen = false;
        }

        void OpenFreshLineForToken(int tokenIndex)
        {
            var tok = tokens[tokenIndex];
            int pos = tok.Start;
            while (true)
            {
                if (MeasureLineWidth(g, paragraph.Substring(pos, tok.End - pos), font) <= maxWidth)
                {
                    lineOpen = true;
                    lineStart = pos;
                    lineEnd = tok.End;
                    return;
                }
                int cut = FindHardWrapCut(paragraph, pos, tok.End, font, maxWidth, g);
                result.Add((paragraph.Substring(pos, cut - pos), baseOffset + pos, baseOffset + cut));
                pos = cut;
            }
        }

        int ti = 0;
        while (ti < tokens.Count)
        {
            if (!lineOpen)
            {
                while (ti < tokens.Count && tokens[ti].IsSpace) ti++;
                if (ti >= tokens.Count) break;
                OpenFreshLineForToken(ti);
                ti++;
                continue;
            }

            int spaceScan = ti;
            while (spaceScan < tokens.Count && tokens[spaceScan].IsSpace) spaceScan++;
            if (spaceScan >= tokens.Count)
            {
                FlushLine();
                break;
            }

            var nextTok = tokens[spaceScan];
            string candidate = paragraph.Substring(lineStart, nextTok.End - lineStart);
            if (MeasureLineWidth(g, candidate, font) <= maxWidth)
            {
                lineEnd = nextTok.End;
                ti = spaceScan + 1;
            }
            else
            {
                FlushLine();
                ti = spaceScan;
            }
        }
        if (lineOpen) FlushLine();
    }

    private static int ClusterLength(string text, int index) =>
        index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;

    private static bool IsCjkCluster(string text, int index)
    {
        int cp = index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1])
            ? char.ConvertToUtf32(text, index)
            : text[index];
        return (cp >= 0x1100 && cp <= 0x115F)
            || (cp >= 0x2E80 && cp <= 0x2FDF)
            || (cp >= 0x3400 && cp <= 0x4DBF)
            || (cp >= 0x4E00 && cp <= 0x9FFF)
            || (cp >= 0xA000 && cp <= 0xA4CF)
            || (cp >= 0xAC00 && cp <= 0xD7A3)
            || (cp >= 0xF900 && cp <= 0xFAFF)
            || (cp >= 0xFF00 && cp <= 0xFF60)
            || (cp >= 0x20000 && cp <= 0x2FA1F);
    }

    /// <summary>Largest cluster-aligned prefix of [start, end) that fits maxWidth (at least one cluster).</summary>
    private static int FindHardWrapCut(string text, int start, int end, Font font, float maxWidth, Graphics g)
    {
        int pos = start;
        int lastFit = start;
        while (pos < end)
        {
            int next = pos + ClusterLength(text, pos);
            string prefix = text.Substring(start, next - start);
            bool fits = MeasureLineWidth(g, prefix, font) <= maxWidth;
            if (fits)
            {
                lastFit = next;
                pos = next;
            }
            else
            {
                if (lastFit == start) lastFit = next; // never return an empty line or stall
                break;
            }
        }
        return lastFit;
    }

    public static RectangleF Measure(
        Point pos,
        string text,
        float fontSize,
        string fontFamily,
        bool bold,
        bool italic,
        bool background,
        float maxWidth = 0,
        TextHAlign align = TextHAlign.Left)
    {
        var font = GetFont(fontFamily, fontSize, bold, italic);
        string display = string.IsNullOrEmpty(text) ? PlaceholderText : NormalizeNewlines(text);
        var lines = LayoutLines(display, font, maxWidth);

        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float maxLineW = 0;
        float totalH = 0;
        float lineH = font.GetHeight(g);
        foreach (var line in lines)
        {
            var sz = g.MeasureString(line.Length > 0 ? line : " ", font);
            maxLineW = Math.Max(maxLineW, sz.Width);
            totalH += lineH;
        }
        if (totalH <= 0) totalH = lineH;
        if (maxWidth > 0) maxLineW = Math.Max(maxLineW, maxWidth);

        int padX = background ? 16 : 8;
        int padY = background ? 12 : 8;
        return new RectangleF(
            pos.X - padX / 2f,
            pos.Y - padY / 2f,
            maxLineW + padX,
            totalH + padY);
    }

    public static RectangleF Measure(TextAnnotation ta) =>
        Measure(ta.Pos, ta.Text, ta.FontSize, ta.FontFamily, ta.Bold, ta.Italic, ta.Background, ta.MaxWidth, ta.Alignment);

    public static void Paint(
        Graphics g,
        Point pos,
        string text,
        float fontSize,
        Color color,
        bool bold,
        bool italic,
        bool stroke,
        bool shadow,
        bool background,
        string fontFamily,
        float maxWidth = 0,
        TextHAlign align = TextHAlign.Left,
        bool isPlaceholder = false)
    {
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var font = GetFont(fontFamily, fontSize, bold, italic);
        string display = isPlaceholder || string.IsNullOrEmpty(text)
            ? (isPlaceholder ? PlaceholderText : text)
            : NormalizeNewlines(text);

        if (isPlaceholder || string.IsNullOrEmpty(text))
            display = PlaceholderText;

        var lines = LayoutLines(display, font, maxWidth);
        float lineH = font.GetHeight(g);

        float contentW = 0;
        foreach (var line in lines)
        {
            var sz = g.MeasureString(line.Length > 0 ? line : " ", font);
            contentW = Math.Max(contentW, sz.Width);
        }
        if (maxWidth > 0) contentW = Math.Max(contentW, maxWidth);

        var drawColor = color;

        if (background && !isPlaceholder)
        {
            var bgRect = Measure(pos, text, fontSize, fontFamily, bold, italic, true, maxWidth, align);
            using var bgPath = SketchRenderer.RoundedRect(bgRect, 8f);
            if (shadow)
            {
                using var shadowPath = SketchRenderer.RoundedRect(
                    new RectangleF(bgRect.X + 2, bgRect.Y + 2, bgRect.Width, bgRect.Height), 8f);
                g.FillPath(BgShadowBrush, shadowPath);
            }
            using var fill = new SolidBrush(color);
            g.FillPath(fill, bgPath);
            if (stroke)
                g.DrawPath(BgStrokePen, bgPath);
            drawColor = UiChrome.OverlayWhite;
        }

        if (isPlaceholder)
        {
            using var ph = new SolidBrush(UiChrome.ToDrawingColor(Theme.AnnotationPlaceholder));
            float y = pos.Y;
            foreach (var line in lines)
            {
                float x = AlignedX(pos.X, contentW, line, font, g, align);
                g.DrawString(line, font, ph, x, y);
                y += lineH;
            }
            g.TextRenderingHint = TextRenderingHint.SystemDefault;
            return;
        }

        float yPos = pos.Y;
        foreach (var line in lines)
        {
            float x = AlignedX(pos.X, contentW, line, font, g, align);
            PaintLine(g, line, font, drawColor, x, yPos, stroke, shadow, background);
            yPos += lineH;
        }

        g.TextRenderingHint = TextRenderingHint.SystemDefault;
    }

    public static void Paint(Graphics g, TextAnnotation ta) =>
        Paint(g, ta.Pos, ta.Text, ta.FontSize, ta.Color, ta.Bold, ta.Italic, ta.Stroke, ta.Shadow,
            ta.Background, ta.FontFamily, ta.MaxWidth, ta.Alignment);

    private static float AlignedX(float originX, float contentW, string line, Font font, Graphics g, TextHAlign align)
    {
        if (align == TextHAlign.Left) return originX;
        float lineW = g.MeasureString(line.Length > 0 ? line : " ", font).Width;
        return align switch
        {
            TextHAlign.Center => originX + (contentW - lineW) / 2f,
            TextHAlign.Right => originX + contentW - lineW,
            _ => originX,
        };
    }

    private static void PaintLine(Graphics g, string line, Font font, Color color, float x, float y,
        bool stroke, bool shadow, bool background)
    {
        if (string.IsNullOrEmpty(line)) return;

        if (shadow && !background)
        {
            g.DrawString(line, font, ShadowBrush1, x + 2, y + 2);
            g.DrawString(line, font, ShadowBrush2, x + 3, y + 3);
        }

        if (stroke && !background)
        {
            // True outline via GraphicsPath (cleaner than 8 offset DrawString copies).
            using var path = new GraphicsPath();
            float em = font.SizeInPoints * g.DpiY / 72f;
            if (font.Unit == GraphicsUnit.Pixel)
                em = font.Size;
            path.AddString(line, font.FontFamily, (int)font.Style, em,
                new PointF(x, y), StringFormat.GenericTypographic);
            float penW = Math.Clamp(em * 0.08f, 1.1f, 4f);
            using var pen = new Pen(Color.FromArgb(160, UiChrome.OverlayBlack), penW) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, path);
            using var fill = new SolidBrush(color);
            g.FillPath(fill, path);
            return;
        }

        using var brush = new SolidBrush(color);
        g.DrawString(line, font, brush, x, y);
    }

    /// <summary>Caret top-left for a character index in multi-line text.</summary>
    public static PointF GetCaretPoint(
        Point pos, string text, int caretIndex, float fontSize, string fontFamily,
        bool bold, bool italic, float maxWidth, TextHAlign align)
    {
        var font = GetFont(fontFamily, fontSize, bold, italic);
        text = NormalizeNewlines(text);
        caretIndex = Math.Clamp(caretIndex, 0, text.Length);

        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float lineH = font.GetHeight(g);

        // Map flat caret index (in original text with \n) onto laid-out line ranges.
        var ranges = LayoutLineRanges(text.Length > 0 ? text : "", font, maxWidth);
        if (ranges.Count == 0) ranges.Add(("", 0, 0));

        float contentW = 0;
        foreach (var (lineText, _, _) in ranges)
            contentW = Math.Max(contentW, g.MeasureString(lineText.Length > 0 ? lineText : " ", font).Width);
        if (maxWidth > 0) contentW = Math.Max(contentW, maxWidth);

        if (text.Length == 0)
            return new PointF(pos.X, pos.Y);

        // Walk original text by hard newlines when wrapping is disabled (exact indices).
        int remaining = caretIndex;
        float y = pos.Y;

        // Prefer hard-newline mapping when maxWidth==0 (exact).
        if (maxWidth <= 0)
        {
            var hard = text.Split('\n');
            for (int i = 0; i < hard.Length; i++)
            {
                int lineLen = hard[i].Length;
                if (remaining <= lineLen)
                {
                    float prefixW = remaining <= 0 ? 0 :
                        g.MeasureString(hard[i][..remaining], font, int.MaxValue, StringFormat.GenericTypographic).Width;
                    float x = AlignedX(pos.X, contentW, hard[i], font, g, align) + prefixW;
                    return new PointF(x, y);
                }
                remaining -= lineLen + 1; // +1 for '\n'
                y += lineH;
            }
            // Past end
            var last = hard[^1];
            float lastW = g.MeasureString(last, font, int.MaxValue, StringFormat.GenericTypographic).Width;
            return new PointF(AlignedX(pos.X, contentW, last, font, g, align) + lastW, pos.Y + lineH * (hard.Length - 1));
        }

        // Soft-wrap: use exact character spans so skipped wrap spaces never shift columns.
        for (int i = 0; i < ranges.Count; i++)
        {
            var (lineText, start, end) = ranges[i];
            if (caretIndex <= end || i == ranges.Count - 1)
            {
                int col = Math.Clamp(caretIndex - start, 0, lineText.Length);
                float prefixW = col <= 0 ? 0 :
                    g.MeasureString(lineText[..col], font, int.MaxValue, StringFormat.GenericTypographic).Width;
                float x = AlignedX(pos.X, contentW, lineText, font, g, align) + prefixW;
                return new PointF(x, y);
            }
            y += lineH;
        }

        return new PointF(pos.X, y);
    }

    /// <summary>Character index nearest to a point (exact line-range mapping, including soft wraps).</summary>
    public static int GetCharIndexAt(
        Point pos, Point click, string text, float fontSize, string fontFamily,
        bool bold, bool italic, float maxWidth, TextHAlign align)
    {
        var font = GetFont(fontFamily, fontSize, bold, italic);
        text = NormalizeNewlines(text);
        if (text.Length == 0) return 0;

        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float lineH = font.GetHeight(g);

        var ranges = LayoutLineRanges(text, font, maxWidth);
        var lines = ranges.ConvertAll(r => r.Text);
        float contentW = 0;
        foreach (var ln in lines)
            contentW = Math.Max(contentW, g.MeasureString(ln.Length > 0 ? ln : " ", font).Width);
        if (maxWidth > 0) contentW = Math.Max(contentW, maxWidth);

        int lineIdx = (int)Math.Floor((click.Y - pos.Y) / lineH);
        lineIdx = Math.Clamp(lineIdx, 0, lines.Count - 1);

        float lineX = AlignedX(pos.X, contentW, lines[lineIdx], font, g, align);
        float relX = click.X - lineX;
        string targetLine = lines[lineIdx];

        int col = targetLine.Length;
        for (int i = 1; i <= targetLine.Length; i++)
        {
            float w = g.MeasureString(targetLine[..i], font, int.MaxValue, StringFormat.GenericTypographic).Width;
            float prev = i == 1 ? 0 :
                g.MeasureString(targetLine[..(i - 1)], font, int.MaxValue, StringFormat.GenericTypographic).Width;
            if (relX <= (prev + w) / 2f)
            {
                col = i - 1;
                break;
            }
        }

        return Math.Clamp(ranges[lineIdx].Start + col, 0, text.Length);
    }

    public static FontStyle ToFontStyle(bool bold, bool italic)
    {
        var s = FontStyle.Regular;
        if (bold) s |= FontStyle.Bold;
        if (italic) s |= FontStyle.Italic;
        return s;
    }

    private static string[]? _systemFonts;

    public const int MaxRecentFonts = 8;
    public const int MaxFavoriteFonts = 12;

    /// <summary>One row in a font picker list.</summary>
    public readonly record struct FontListEntry(string Name, bool IsFavorite, bool IsRecent);

    public static string[] GetSystemFonts()
    {
        if (_systemFonts != null) return _systemFonts;
        using var fonts = new InstalledFontCollection();
        _systemFonts = fonts.Families
            .Select(f => f.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return _systemFonts;
    }

    public static string[] FilterFonts(string? search)
    {
        var all = GetSystemFonts();
        if (string.IsNullOrWhiteSpace(search)) return all;
        var terms = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return all.Where(f =>
        {
            foreach (var term in terms)
                if (f.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            return true;
        }).ToArray();
    }

    public static List<string> ParseFontList(string? serialized, int max)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(serialized)) return result;
        foreach (var part in serialized.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            if (result.Any(r => string.Equals(r, part, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(part);
            if (result.Count >= max) break;
        }
        return result;
    }

    public static List<string> ParseRecentFonts(string? serialized) => ParseFontList(serialized, MaxRecentFonts);
    public static List<string> ParseFavoriteFonts(string? serialized) => ParseFontList(serialized, MaxFavoriteFonts);

    public static string SerializeFontList(IEnumerable<string> fonts, int max) =>
        string.Join(";", fonts.Where(f => !string.IsNullOrWhiteSpace(f)).Take(max));

    public static string SerializeRecentFonts(IEnumerable<string> fonts) => SerializeFontList(fonts, MaxRecentFonts);
    public static string SerializeFavoriteFonts(IEnumerable<string> fonts) => SerializeFontList(fonts, MaxFavoriteFonts);

    /// <summary>Moves <paramref name="family"/> to the front of the recent list (deduped, capped).</summary>
    public static List<string> PushRecentFont(IReadOnlyList<string> current, string family)
    {
        var list = current?.ToList() ?? new List<string>();
        if (string.IsNullOrWhiteSpace(family)) return list;
        list.RemoveAll(f => string.Equals(f, family, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, family);
        if (list.Count > MaxRecentFonts)
            list.RemoveRange(MaxRecentFonts, list.Count - MaxRecentFonts);
        return list;
    }

    public static List<string> ToggleFavoriteFont(IReadOnlyList<string> current, string family)
    {
        var list = current?.ToList() ?? new List<string>();
        if (string.IsNullOrWhiteSpace(family)) return list;
        int existing = list.FindIndex(f => string.Equals(f, family, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
            list.RemoveAt(existing);
        else
        {
            list.Insert(0, family);
            if (list.Count > MaxFavoriteFonts)
                list.RemoveRange(MaxFavoriteFonts, list.Count - MaxFavoriteFonts);
        }
        return list;
    }

    public static bool IsInList(IReadOnlyList<string>? list, string family) =>
        list is not null && list.Any(f => string.Equals(f, family, StringComparison.OrdinalIgnoreCase));

    private static string? CanonicalName(string[] all, string name) =>
        all.FirstOrDefault(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Ordered font picker rows: favorites → recents (non-fav) → rest.
    /// <paramref name="pinnedCount"/> is how many leading rows are fav+recent (for the separator).
    /// </summary>
    public static FontListEntry[] GetOrderedFontEntries(
        string? search,
        IReadOnlyList<string>? favorites,
        IReadOnlyList<string>? recents,
        out int pinnedCount)
    {
        var all = FilterFonts(search);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var head = new List<FontListEntry>();

        void AddPinned(IReadOnlyList<string>? source, bool asFavorite, bool asRecent)
        {
            if (source is null) return;
            foreach (var raw in source)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var canonical = CanonicalName(all, raw);
                if (canonical is null) continue;
                if (!used.Add(canonical)) continue;
                bool fav = asFavorite || IsInList(favorites, canonical);
                bool rec = asRecent || IsInList(recents, canonical);
                head.Add(new FontListEntry(canonical, fav, rec));
            }
        }

        // Favorites first (keep user order), then recents not already listed.
        AddPinned(favorites, asFavorite: true, asRecent: false);
        AddPinned(recents, asFavorite: false, asRecent: true);

        pinnedCount = head.Count;

        var rest = all
            .Where(a => !used.Contains(a))
            .Select(a => new FontListEntry(a, IsInList(favorites, a), IsInList(recents, a)));

        return head.Concat(rest).ToArray();
    }

    /// <summary>Legacy helper: ordered names only (favorites+recents first).</summary>
    public static string[] GetOrderedFonts(string? search, IReadOnlyList<string>? recents, out int recentCount)
        => GetOrderedFonts(search, favorites: null, recents, out recentCount);

    public static string[] GetOrderedFonts(
        string? search,
        IReadOnlyList<string>? favorites,
        IReadOnlyList<string>? recents,
        out int pinnedCount)
    {
        var entries = GetOrderedFontEntries(search, favorites, recents, out pinnedCount);
        return entries.Select(e => e.Name).ToArray();
    }

    /// <summary>Draws a compact 5-point star (pixel-snapped). Filled = favorite; stroke = recent/toggle hint.</summary>
    public static void DrawSmallStar(Graphics g, float cx, float cy, float radius, bool filled, Color color)
    {
        // Snap to half-pixels for crisper small glyphs
        cx = MathF.Round(cx * 2f) / 2f;
        cy = MathF.Round(cy * 2f) / 2f;
        radius = Math.Max(3.5f, radius);

        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double ang = -Math.PI / 2 + i * Math.PI / 5;
            float r = (i % 2 == 0) ? radius : radius * 0.42f;
            pts[i] = new PointF(cx + (float)(Math.Cos(ang) * r), cy + (float)(Math.Sin(ang) * r));
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        path.AddPolygon(pts);
        if (filled)
        {
            using var b = new SolidBrush(color);
            g.FillPath(b, path);
        }
        else
        {
            using var pen = new Pen(color, 1.1f) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, path);
        }
    }

    /// <summary>Applies crisp text settings for font-name lists on dark chrome.</summary>
    public static void ApplyCrispListText(Graphics g)
    {
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }
}
