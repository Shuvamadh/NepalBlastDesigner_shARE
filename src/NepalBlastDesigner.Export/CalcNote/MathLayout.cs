using System.Globalization;
using System.Text;

namespace NepalBlastDesigner.Export.CalcNote;

/// <summary>A measured, drawable piece of typeset maths. Draw(x, baselineY) uses top-left based page coordinates (y grows downwards).</summary>
internal abstract class MathBox
{
    public double Width;
    public double Ascent;   // above baseline, positive
    public double Descent;  // below baseline, positive
    public double Height => Ascent + Descent;
    public abstract void Draw(PdfContent c, double x, double y);
}

/// <summary>Typographic clean-up of plain (non-math) text: unit powers, plus-minus, inequality signs.</summary>
internal static class RichText
{
    public static readonly char[] SymbolChars = ['\u2265', '\u2264', '\u2192'];
    private static readonly System.Text.RegularExpressions.Regex UnitPow = new(
        @"(?<![A-Za-z0-9])((?:kg/s?|g/|t/|m/)?(?:cm|mm|km|sm|m))([23])(?![A-Za-z0-9])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex Caret = new(@"\^\{?([23])\}?", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static string Normalize(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        s = s.Replace("+-", "\u00B1").Replace(">=", "\u2265").Replace("<=", "\u2264");
        s = Caret.Replace(s, m => m.Groups[1].Value == "2" ? "\u00B2" : "\u00B3");
        s = UnitPow.Replace(s, m => m.Groups[1].Value + (m.Groups[2].Value == "2" ? "\u00B2" : "\u00B3"));
        return s;
    }
}

/// <summary>Parser, measurement and drawing of the small TeX subset documented in CalcNoteModel.cs. Never throws: a malformed
/// string is drawn as its raw text.</summary>
internal static class MathLayout
{
    public static MathBox Parse(string? markup, double size, string color, bool upright = false, bool bold = false)
    {
        markup ??= "";
        try
        {
            Parser p = new(markup, size, color, upright, bold);
            MathBox box = p.ParseTop();
            return box;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new TextBox(PdfFont.Helvetica, size, color, markup);
        }
    }

    /// <summary>Plain (non-math) text on one line, so that spaces are kept.</summary>
    public static MathBox Plain(string text, double size, string color, bool bold = false, bool italic = false)
        => new TextBox(bold ? PdfFont.TimesBold : italic ? PdfFont.TimesItalic : PdfFont.TimesRoman, size, color, RichText.Normalize(text));

    public static bool LooksNumeric(string s)
        => s.Length > 0 && s.All(ch => char.IsDigit(ch) || ch is '.' or ',' or '-' or '+' or 'e' or 'E' or '−') && s.Any(char.IsDigit);

    // ---------------------------------------------------------------- boxes
    private const double AscRatio = 0.70, DescRatio = 0.21;

    internal static double RichWidth(PdfFont font, string text, double size)
    {
        if (font == PdfFont.Symbol || text.IndexOfAny(RichText.SymbolChars) < 0) return PdfFontMetrics.Width(font, text, size);
        double w = 0;
        foreach (char ch in text) w += PdfFontMetrics.Width(Array.IndexOf(RichText.SymbolChars, ch) >= 0 ? PdfFont.Symbol : font, ch.ToString(), size);
        return w;
    }

    /// <summary>Boxes side by side on one baseline.</summary>
    public static MathBox Seq(double size, params MathBox[] boxes) => new RowBox([.. boxes], size);

    private sealed class TextBox : MathBox
    {
        private readonly PdfFont _font; private readonly double _size; private readonly string _color; private readonly string _text;
        public TextBox(PdfFont font, double size, string color, string text)
        {
            _font = font; _size = size; _color = color; _text = text;
            Width = RichWidth(font, text, size);
            Ascent = AscRatio * size; Descent = DescRatio * size;
        }
        public override void Draw(PdfContent c, double x, double y) => c.TextRich(x, y, _font, _size, _color, _text);
    }

    private sealed class Space : MathBox
    {
        public Space(double w) { Width = w; }
        public override void Draw(PdfContent c, double x, double y) { }
    }

    private sealed class RowBox : MathBox
    {
        public readonly List<MathBox> Items;
        public RowBox(List<MathBox> items, double size)
        {
            Items = items;
            Ascent = items.Count == 0 ? AscRatio * size : items.Max(i => i.Ascent);
            Descent = items.Count == 0 ? DescRatio * size : items.Max(i => i.Descent);
            Width = items.Sum(i => i.Width);
        }
        public override void Draw(PdfContent c, double x, double y)
        {
            foreach (MathBox b in Items) { b.Draw(c, x, y); x += b.Width; }
        }
    }

    private sealed class ScriptBox : MathBox
    {
        public MathBox Base; public MathBox? Sup, Sub;
        private readonly double _size; private double _rise, _drop;
        public ScriptBox(MathBox b, double size) { Base = b; _size = size; Recompute(); }
        public void Recompute()
        {
            _rise = Sup is null ? 0 : Math.Max(0.36 * _size, Base.Ascent - Sup.Ascent * 0.55);
            _drop = Sub is null ? 0 : Math.Max(0.17 * _size, Base.Descent * 0.5 + 0.12 * _size);
            Width = Base.Width + Math.Max(Sup?.Width ?? 0, Sub?.Width ?? 0) + (Sup is not null || Sub is not null ? 0.04 * _size : 0);
            Ascent = Math.Max(Base.Ascent, Sup is null ? 0 : _rise + Sup.Ascent);
            Descent = Math.Max(Base.Descent, Sub is null ? 0 : _drop + Sub.Descent);
        }
        public override void Draw(PdfContent c, double x, double y)
        {
            Base.Draw(c, x, y);
            double sx = x + Base.Width + 0.02 * _size;
            Sup?.Draw(c, sx, y - _rise);
            Sub?.Draw(c, sx, y + _drop);
        }
    }

    private sealed class FracBox : MathBox
    {
        private readonly MathBox _num, _den; private readonly double _size, _axis, _gap, _pad;
        public FracBox(MathBox num, MathBox den, double size)
        {
            _num = num; _den = den; _size = size;
            _axis = 0.26 * size; _gap = 0.14 * size; _pad = 0.12 * size;
            Width = Math.Max(num.Width, den.Width) + 2 * _pad;
            Ascent = _axis + _gap + num.Height;
            Descent = Math.Max(0, den.Height + _gap - _axis);
        }
        public override void Draw(PdfContent c, double x, double y)
        {
            double bar = y - _axis;
            _num.Draw(c, x + (Width - _num.Width) / 2, bar - _gap - _num.Descent);
            _den.Draw(c, x + (Width - _den.Width) / 2, bar + _gap + _den.Ascent);
            c.Line(x + _pad * 0.4, bar, x + Width - _pad * 0.4, bar, _color, Math.Max(0.45, _size * 0.045));
        }
        private string _color = "#1F2328";
        public FracBox WithColor(string color) { _color = color; return this; }
    }

    private sealed class SqrtBox : MathBox
    {
        private readonly MathBox _inner; private readonly double _size, _radW, _topPad; private readonly string _color;
        public SqrtBox(MathBox inner, double size, string color)
        {
            _inner = inner; _size = size; _color = color;
            _radW = 0.62 * size; _topPad = 0.14 * size;
            Width = _radW + inner.Width + 0.14 * size;
            Ascent = inner.Ascent + _topPad + 0.05 * size;
            Descent = inner.Descent + 0.02 * size;
        }
        public override void Draw(PdfContent c, double x, double y)
        {
            double top = y - Ascent + 0.05 * _size, bottom = y + _inner.Descent + 0.02 * _size;
            double lw = Math.Max(0.5, _size * 0.05);
            List<(double, double)> pts =
            [
                (x + 0.04 * _size, y - 0.28 * _size),
                (x + 0.17 * _size, y - 0.34 * _size),
                (x + 0.34 * _size, bottom),
                (x + _radW - 0.04 * _size, top),
                (x + Width, top)
            ];
            c.Polyline(pts, false, null, _color, lw);
            _inner.Draw(c, x + _radW, y);
        }
    }

    private sealed class DelimBox : MathBox
    {
        private readonly char _open, _close; private readonly MathBox _inner; private readonly double _size, _dw; private readonly bool _tall; private readonly string _color;
        public DelimBox(char open, char close, MathBox inner, double size, string color)
        {
            _open = open; _close = close; _inner = inner; _size = size; _color = color;
            _tall = inner.Ascent > 0.86 * size || inner.Descent > 0.3 * size;
            _dw = _tall ? 0.30 * size : 0;
            double openW = open == '\0' ? 0 : _tall ? _dw : PdfFontMetrics.Width(PdfFont.TimesRoman, open.ToString(), size);
            double closeW = close == '\0' ? 0 : _tall ? _dw : PdfFontMetrics.Width(PdfFont.TimesRoman, close.ToString(), size);
            Width = openW + inner.Width + closeW;
            Ascent = _tall ? inner.Ascent + 0.08 * size : Math.Max(inner.Ascent, AscRatio * size);
            Descent = _tall ? inner.Descent + 0.08 * size : Math.Max(inner.Descent, DescRatio * size);
            _openW = openW;
        }
        private readonly double _openW;
        public override void Draw(PdfContent c, double x, double y)
        {
            if (!_tall)
            {
                if (_open != '\0') c.Text(x, y, PdfFont.TimesRoman, _size, _color, _open.ToString());
                _inner.Draw(c, x + _openW, y);
                if (_close != '\0') c.Text(x + _openW + _inner.Width, y, PdfFont.TimesRoman, _size, _color, _close.ToString());
                return;
            }
            double top = y - Ascent, bot = y + Descent, lw = Math.Max(0.5, _size * 0.05);
            if (_open != '\0') Delim(c, x, top, bot, _open, true, lw);
            _inner.Draw(c, x + _openW, y);
            if (_close != '\0') Delim(c, x + _openW + _inner.Width, top, bot, _close, false, lw);
        }
        private void Delim(PdfContent c, double x, double top, double bot, char ch, bool left, double lw)
        {
            double w = _dw;
            if (ch is '(' or ')')
            {
                double xe = left ? x + w * 0.85 : x + w * 0.15, xm = left ? x + w * 0.1 : x + w * 0.9;
                c.MoveTo(xe, top + 0.5);
                c.CurveTo(xm, top + (bot - top) * 0.25, xm, bot - (bot - top) * 0.25, xe, bot - 0.5);
                c.Paint(null, _color, lw);
            }
            else
            {
                double xa = left ? x + w * 0.8 : x + w * 0.2, xb = left ? x + w * 0.2 : x + w * 0.8;
                c.Polyline([(xa, top), (xb, top), (xb, bot), (xa, bot)], false, null, _color, lw);
            }
        }
    }

    // ---------------------------------------------------------------- parser
    private sealed class Parser
    {
        private readonly string _s; private int _i; private readonly double _size; private readonly string _color; private readonly bool _forceUpright, _bold;
        private int _depth;
        private static readonly Dictionary<string, string> Symbols = new()
        {
            ["rho"] = "ρ", ["phi"] = "φ", ["alpha"] = "α", ["beta"] = "β", ["pi"] = "π", ["Delta"] = "Δ",
            ["sigma"] = "σ", ["mu"] = "μ", ["lambda"] = "λ", ["theta"] = "θ", ["Sigma"] = "Σ",
            ["gamma"] = "γ", ["delta"] = "δ", ["epsilon"] = "ε", ["tau"] = "τ", ["omega"] = "ω", ["Omega"] = "Ω",
            ["eta"] = "η", ["nu"] = "ν", ["chi"] = "χ", ["psi"] = "ψ", ["kappa"] = "κ", ["xi"] = "ξ",
            ["Phi"] = "Φ", ["Gamma"] = "Γ", ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Pi"] = "Π", ["Psi"] = "Ψ"
        };
        private static readonly Dictionary<string, string> Operators = new()
        {
            ["cdot"] = "·", ["times"] = "×", ["le"] = "≤", ["leq"] = "≤", ["ge"] = "≥", ["geq"] = "≥",
            ["approx"] = "≈", ["pm"] = "±", ["to"] = "→", ["ne"] = "≠", ["infty"] = "∞", ["deg"] = "°"
        };

        public Parser(string s, double size, string color, bool upright, bool bold) { _s = s; _size = size; _color = color; _forceUpright = upright; _bold = bold; }

        public MathBox ParseTop()
        {
            List<MathBox> items = ParseItems('\0', _size);
            return new RowBox(items, _size);
        }

        private PdfFont Upright => _bold ? PdfFont.TimesBold : PdfFont.TimesRoman;
        private bool _closed;

        // Parses until the closer (consumed) or end. Returns items of a row.
        private List<MathBox> ParseItems(char closer, double size)
        {
            if (++_depth > 40) { _depth--; _i = _s.Length; return []; }
            List<MathBox> items = [];
            bool closedHere = false;
            bool operand = false;     // last emitted thing was an operand (so a following + - is binary)
            while (_i < _s.Length)
            {
                char ch = _s[_i];
                if (ch == closer && closer != '\0') { _i++; closedHere = true; break; }
                if (ch == '}') { if (closer != '\0') break; _i++; continue; }
                if (char.IsWhiteSpace(ch)) { _i++; continue; }
                if (ch == '\\') { ParseCommand(items, size, ref operand); continue; }
                if (ch is '_' or '^') { _i++; AttachScript(items, ch == '^', size); continue; }
                if (ch == '{') { _i++; items.Add(new RowBox(ParseItems('}', size), size)); operand = true; continue; }
                if (ch is '(' or '[')
                {
                    char close = ch == '(' ? ')' : ']';
                    _i++;
                    List<MathBox> inner = ParseItems(close, size);
                    bool matched = _closed;
                    items.Add(new DelimBox(ch, matched ? close : '\0', new RowBox(inner, size), size, _color));
                    operand = true; continue;
                }
                if (char.IsLetter(ch) && ch < 128)
                {
                    int j = _i; while (j < _s.Length && char.IsLetter(_s[j]) && _s[j] < 128) j++;
                    string run = _s[_i..j]; _i = j;
                    PdfFont f = run.Length == 1 && !_forceUpright ? PdfFont.TimesItalic : Upright;
                    items.Add(new TextBox(f, size, _color, run)); operand = true; continue;
                }
                if (char.IsDigit(ch) || (ch is '.' && _i + 1 < _s.Length && char.IsDigit(_s[_i + 1])))
                {
                    int j = _i;
                    while (j < _s.Length && (char.IsDigit(_s[j]) || (_s[j] == '.' && j + 1 < _s.Length && char.IsDigit(_s[j + 1])))) j++;
                    items.Add(new TextBox(Upright, size, _color, _s[_i..j])); _i = j; operand = true; continue;
                }
                // operators and punctuation
                if (ch == ':' && _i + 1 < _s.Length && _s[_i + 1] == '=') { _i += 2; AddBinary(items, ":=", size); operand = false; continue; }
                if (ch is '=' or '<' or '>') { _i++; AddBinary(items, ch.ToString(), size); operand = false; continue; }
                if (ch is '+' or '-' or '−')
                {
                    _i++;
                    if (operand) AddBinary(items, ch == '+' ? "+" : "−", size);
                    else items.Add(ch == '+' ? new TextBox(Upright, size, _color, "+") : MinusBox(size));
                    operand = false; continue;
                }
                if (ch is '*') { _i++; AddBinary(items, "·", size); operand = false; continue; }
                if (ch is '×' or '·' or '±' or '≤' or '≥' or '≈' or '≠' or '→')
                { _i++; AddBinary(items, ch.ToString(), size); operand = false; continue; }
                if (ch == ',') { _i++; items.Add(new TextBox(Upright, size, _color, ",")); items.Add(new Space(0.22 * size)); operand = false; continue; }
                if (ch == '/') { _i++; items.Add(new TextBox(Upright, size, _color, "/")); operand = false; continue; }
                _i++;
                if (PdfFontMetrics.HasSymbol(ch) && ch > 127) { items.Add(new TextBox(PdfFont.Symbol, size, _color, ch.ToString())); operand = true; continue; }
                items.Add(new TextBox(Upright, size, _color, ch.ToString())); operand = ch is not ('(' or '[');
            }
            _depth--;
            _closed = closedHere;
            return items;
        }

        private MathBox MinusBox(double size) => new TextBox(PdfFont.Symbol, size, _color, "−");

        private void AddBinary(List<MathBox> items, string op, double size)
        {
            PdfFont f = op is ":=" ? Upright : op.Length == 1 && PdfFontMetrics.HasSymbol(op[0]) && op[0] is '−' or '≤' or '≥' or '≈' or '≠' or '→' ? PdfFont.Symbol : Upright;
            double pad = 0.24 * size;
            items.Add(new Space(pad));
            items.Add(new TextBox(f, size, _color, op));
            items.Add(new Space(pad));
        }

        private void AttachScript(List<MathBox> items, bool sup, double size)
        {
            MathBox arg = ParseArgument(size * 0.7);
            if (items.Count == 0) items.Add(new Space(0));
            ScriptBox sb;
            if (items[^1] is ScriptBox existing && ((sup && existing.Sup is null) || (!sup && existing.Sub is null))) sb = existing;
            else { sb = new ScriptBox(items[^1], size); items[^1] = sb; }
            if (sup) sb.Sup = arg; else sb.Sub = arg;
            sb.Recompute();
        }

        // A script / command argument: {group} or a single token.
        private MathBox ParseArgument(double size)
        {
            while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            if (_i >= _s.Length) return new RowBox([], size);
            if (_s[_i] == '{') { _i++; return new RowBox(ParseItems('}', size), size); }
            if (_s[_i] == '\\')
            {
                List<MathBox> one = []; bool op = false;
                ParseCommand(one, size, ref op);
                return new RowBox(one, size);
            }
            char ch = _s[_i];
            if (char.IsLetterOrDigit(ch))
            {
                int j = _i + 1;
                if (char.IsDigit(ch)) while (j < _s.Length && char.IsDigit(_s[j])) j++;
                string tok = _s[_i..j]; _i = j;
                PdfFont f = char.IsLetter(ch) && !_forceUpright ? PdfFont.TimesItalic : Upright;
                return new TextBox(f, size, _color, tok);
            }
            _i++;
            if (ch is '-' or '−') return MinusBox(size);
            return new TextBox(Upright, size, _color, ch.ToString());
        }

        private string ReadGroupRaw()
        {
            while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            if (_i >= _s.Length || _s[_i] != '{') return "";
            int depth = 0, start = _i + 1;
            for (; _i < _s.Length; _i++)
            {
                if (_s[_i] == '{') depth++;
                else if (_s[_i] == '}' && --depth == 0) { string r = _s[start.._i]; _i++; return r; }
            }
            return _s[start..];
        }

        private void ParseCommand(List<MathBox> items, double size, ref bool operand)
        {
            _i++; // backslash
            int j = _i; while (j < _s.Length && char.IsLetter(_s[j])) j++;
            if (j == _i)
            {
                // escaped symbol such as \{ or \\ : draw it literally
                if (_i < _s.Length) { items.Add(new TextBox(Upright, size, _color, _s[_i].ToString())); _i++; }
                operand = true; return;
            }
            string name = _s[_i..j]; _i = j;
            switch (name)
            {
                case "frac":
                {
                    MathBox num = ParseArgument(size), den = ParseArgument(size);
                    items.Add(new FracBox(num, den, size).WithColor(_color)); operand = true; return;
                }
                case "sqrt":
                {
                    MathBox inner = ParseArgument(size);
                    items.Add(new SqrtBox(inner, size, _color)); operand = true; return;
                }
                case "text":
                {
                    string raw = ReadGroupRaw();
                    items.Add(new TextBox(_bold ? PdfFont.TimesBold : PdfFont.TimesRoman, size, _color, RichText.Normalize(raw))); operand = true; return;
                }
                case "left": case "right": return;
            }
            if (Symbols.TryGetValue(name, out string? g)) { items.Add(new TextBox(PdfFont.Symbol, size, _color, g)); operand = true; return; }
            if (Operators.TryGetValue(name, out string? o))
            {
                if (o == "∞" || o == "°") { items.Add(new TextBox(PdfFont.Symbol, size, _color, o)); operand = true; }
                else { AddBinary(items, o, size); operand = false; }
                return;
            }
            // unknown command: show it as upright text
            items.Add(new TextBox(Upright, size, _color, name)); operand = true;
        }
    }
}
