using System.Globalization;
using System.Text;

namespace ForeverScout.Core;

/// <summary>
/// En Lua-tabell som data. Nycklar normaliseras: heltal blir <see cref="long"/>, övriga tal <see cref="double"/>,
/// strängar <see cref="string"/>, booleaner <see cref="bool"/>. Värden är long/double/string/bool/LuaTable (nil hoppas över).
/// </summary>
public sealed class LuaTable
{
    private readonly Dictionary<object, object> _map = new();
    private readonly List<object> _order = new();

    /// <summary>Källtextens längd (tecken) per fält – bara ifylld för tabeller på nivå 1 (rot-tabellen i en global).</summary>
    public Dictionary<object, int> SourceLength { get; } = new();

    public int Count => _map.Count;
    public IEnumerable<object> Keys => _order;
    public IEnumerable<KeyValuePair<object, object>> Pairs => _order.Select(k => new KeyValuePair<object, object>(k, _map[k]));

    public object? this[object key]
    {
        get => _map.TryGetValue(LuaParser.NormalizeKey(key), out var v) ? v : null;
        set
        {
            var k = LuaParser.NormalizeKey(key);
            if (value is null) { if (_map.Remove(k)) _order.Remove(k); return; }
            if (!_map.ContainsKey(k)) _order.Add(k);
            _map[k] = value;
        }
    }

    public LuaTable? Table(object key) => this[key] as LuaTable;
    public string? Str(object key) => this[key] as string;
    public long? Int(object key) => this[key] switch { long l => l, double d when d == Math.Floor(d) => (long)d, _ => null };
    public double? Num(object key) => this[key] switch { long l => l, double d => d, _ => null };

    /// <summary>Positionella element 1..n (Lua-sekvens).</summary>
    public IEnumerable<object> Array()
    {
        for (long i = 1; _map.TryGetValue(i, out var v); i++) yield return v;
    }
}

/// <summary>Parsfel. <see cref="Reason"/> är en språkneutral kod (t.ex. "expected-value"), Detail = radnummer.</summary>
public sealed class LuaParseException(string reason, int line) : ScoutException(ErrorCodes.LuaParse, line.ToString(System.Globalization.CultureInfo.InvariantCulture))
{
    public string Reason { get; } = reason;
    public int Line { get; } = line;
}

/// <summary>
/// Säker parser för SavedVariables: förstår bara tilldelningar <c>Namn = literal</c> där literal är
/// tabell, sträng, tal, boolean eller nil. Kör aldrig kod; funktionsanrop, operatorer m.m. ger fel.
/// </summary>
public sealed class LuaParser
{
    public const int MaxDepth = 64;

    private readonly string _s;
    private int _p;
    private int _line = 1;

    private readonly bool _bytes;
    private readonly bool _raw;
    /// <summary>1.0.20: kasseringsläget (<see cref="ParseField"/>) – värden läses och kontrolleras men behålls inte.</summary>
    private bool _discard;

    private LuaParser(string source, bool bytes = false, bool raw = false) { _s = source; _bytes = bytes; _raw = raw; }

    /// <summary>
    /// Som <see cref="ParseGlobals(byte[])"/>, men strängarna lämnas som råa byte (1 tecken = 1 byte, Latin-1) och
    /// avkodas inte som UTF-8. Behövs för binära strängar, t.ex. Auctionators CBOR-kodade realmdata
    /// (<see cref="AuctionatorReader"/>). Hämta byte med <c>Encoding.Latin1.GetBytes(s)</c>.
    /// </summary>
    public static Dictionary<string, object?> ParseGlobalsRaw(byte[] bytes)
    {
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var text = Encoding.Latin1.GetString(bytes, start, bytes.Length - start);
        return ParseGlobalsCore(new LuaParser(text, bytes: true, raw: true));
    }

    /// <summary>
    /// Parsar filens råa byte: strängar i SavedVariables är UTF-8-byte (även via \ddd-escapes),
    /// så vi läser som Latin-1 (1 byte = 1 tecken) och avkodar varje sträng som UTF-8 efteråt.
    /// </summary>
    public static Dictionary<string, object?> ParseGlobals(byte[] bytes)
    {
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var text = Encoding.Latin1.GetString(bytes, start, bytes.Length - start);
        return ParseGlobalsCore(new LuaParser(text, bytes: true));
    }

    private string Finish(string s)
    {
        if (!_bytes || _raw) return s;
        foreach (var ch in s) if (ch > 0x7F) return Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(s));
        return s;
    }

    /// <summary>Parsar en hel SavedVariables-fil och returnerar dess globaler.</summary>
    public static Dictionary<string, object?> ParseGlobals(string source) => ParseGlobalsCore(new LuaParser(source));

    private static Dictionary<string, object?> ParseGlobalsCore(LuaParser p)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        p.SkipWs();
        if (p.Peek() == '﻿') { p._p++; p.SkipWs(); }
        while (!p.Eof)
        {
            var name = p.ReadName() ?? throw p.Error("expected-global-name");
            p.SkipWs();
            p.Expect('=');
            var value = p.ParseValue(0);
            result[name] = value;
            p.SkipWs();
            if (p.Peek() == ';') { p._p++; p.SkipWs(); }
        }
        return result;
    }

    /// <summary>
    /// 1.0.20: läser BARA fältet <paramref name="field"/> i globalen <paramref name="global"/> ur en SavedVariables-fil
    /// (strängarna avkodas som UTF-8, som i <see cref="ParseGlobals(byte[])"/>). Hela filen kontrolleras syntaktiskt – en
    /// halvskriven fil ger <see cref="LuaParseException"/> – men inget annat behålls: övriga globaler och övriga fält i
    /// globalen läses i kasseringsläge, där inga strängar byggs och inga tabeller fylls. Används för Forever Marketplaces
    /// fil (<see cref="TradePrices"/>), vars övriga fält innehåller spelarnamn, GUID:er och chattmeddelanden.
    /// </summary>
    /// <returns>Fältets värde (long/double/string/bool/LuaTable), eller null om globalen eller fältet saknas.</returns>
    public static object? ParseField(byte[] bytes, string global, string field) =>
        ParseFields(bytes, global, new Dictionary<string, IReadOnlySet<string>?>(StringComparer.Ordinal) { [field] = null }).GetValueOrDefault(field);

    /// <summary>
    /// 1.0.21: som <see cref="ParseField"/>, men flera fält i ETT pass över filen. Värdet per fält i
    /// <paramref name="fields"/> styr hur fältet läses:
    /// <list type="bullet">
    /// <item><c>null</c>: hela fältets värde läses in (som <see cref="ParseField"/>).</item>
    /// <item>en nyckelmängd: fältet läses som en lista av rader (tabeller) där BARA de nycklarna behålls, och bara med
    /// enkla värden (tal, sträng, boolean). Radernas övriga nycklar, nästlade tabeller och allt i listan som inte är en
    /// tabell läses i kasseringsläge – de finns aldrig i minnet som data. Raderna numreras 1..n i filens ordning. Är
    /// fältet inte en tabell blir värdet <c>false</c> (inget av innehållet behålls).</item>
    /// </list>
    /// Allt annat i filen – övriga globaler och övriga fält i globalen – kasseras som förut.
    /// </summary>
    /// <returns>De fält som fanns (saknade fält finns inte med).</returns>
    public static Dictionary<string, object?> ParseFields(byte[] bytes, string global, IReadOnlyDictionary<string, IReadOnlySet<string>?> fields)
    {
        int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var p = new LuaParser(Encoding.Latin1.GetString(bytes, start, bytes.Length - start), bytes: true);
        var found = new Dictionary<string, object?>(StringComparer.Ordinal);
        p.SkipWs();
        if (p.Peek() == '﻿') { p._p++; p.SkipWs(); }
        while (!p.Eof)
        {
            var name = p.ReadName() ?? throw p.Error("expected-global-name");
            p.SkipWs();
            p.Expect('=');
            p.SkipWs();
            if (name == global && p.Peek() == '{') { found.Clear(); p.ParseOnlyFields(fields, found); }
            else
            {
                if (name == global) found.Clear(); // globalen är inte en tabell (eller tilldelas om): inget fält
                p.Discard();
            }
            p.SkipWs();
            if (p.Peek() == ';') { p._p++; p.SkipWs(); }
        }
        return found;
    }

    /// <summary>Läser ett värde utan att behålla något av det (kasseringsläget).</summary>
    private void Discard()
    {
        bool was = _discard;
        _discard = true;
        try { ParseValue(0); }
        finally { _discard = was; }
    }

    /// <summary>1.0.21: läser ett värde på nivån <paramref name="depth"/> utan att behålla något av det. True om det inte var nil.</summary>
    private bool DiscardValue(int depth)
    {
        bool was = _discard;
        _discard = true;
        try { return ParseValue(depth) is not null; }
        finally { _discard = was; }
    }

    /// <summary>
    /// 1.0.21: läser en eventuell nyckel (<c>[uttryck] =</c> eller <c>namn =</c>) framför ett tabellelement. Null = ett
    /// positionellt element (positionen står kvar på värdet). Med <paramref name="keep"/> falskt läses nyckeln i
    /// kasseringsläge (en sträng blir då tom) – bara ATT det fanns en nyckel är känt.
    /// </summary>
    private object? ReadElementKey(int depth, bool keep)
    {
        SkipWs();
        if (Peek() == '[' && Peek(1) != '[' && Peek(1) != '=')
        {
            _p++;
            object? key;
            bool was = _discard;
            _discard = !keep || was;
            try { key = ParseValue(depth) ?? throw Error("nil-key"); }
            finally { _discard = was; }
            Expect(']');
            Expect('=');
            return key;
        }
        int save = _p, saveLine = _line;
        var name = ReadName();
        SkipWs();
        if (name != null && name is not ("true" or "false" or "nil") && Peek() == '=' && Peek(1) != '=') { _p++; return name; }
        _p = save; _line = saveLine;
        return null;
    }

    /// <summary>Efter ett tabellelement: true = fler element följer, false = tabellen är slut.</summary>
    private bool NextElement()
    {
        SkipWs();
        char sep = Peek();
        if (sep == ',' || sep == ';') { _p++; return true; }
        if (sep == '}') { _p++; return false; }
        throw Error("expected-separator");
    }

    /// <summary>
    /// 1.0.21: en lista av rader (nivå 2 i globalen) där bara nycklarna i <paramref name="allowed"/> behålls – se
    /// <see cref="ParseFields"/>. Listans egna nycklar (om den har några) kasseras: raderna numreras i filens ordning.
    /// </summary>
    private object? ParseRowList(IReadOnlySet<string> allowed)
    {
        SkipWs();
        if (Peek() != '{') return DiscardValue(1) ? false : null; // inte en lista: inget av innehållet behålls
        _p++;
        var list = new LuaTable();
        long n = 1;
        while (true)
        {
            SkipWs();
            if (Peek() == '}') { _p++; return list; }
            ReadElementKey(2, keep: false);
            SkipWs();
            if (Peek() == '{' && !_discard) list[n++] = ParseRow(allowed);
            else DiscardValue(2);
            if (!NextElement()) return list;
        }
    }

    /// <summary>1.0.21: en rad (nivå 3): bara tillåtna nycklar med enkla värden behålls, resten läses i kasseringsläge.</summary>
    private LuaTable ParseRow(IReadOnlySet<string> allowed)
    {
        Expect('{');
        var row = new LuaTable();
        while (true)
        {
            SkipWs();
            if (Peek() == '}') { _p++; return row; }
            // Nyckeln behövs för jämförelsen – den behålls bara om den är tillåten.
            var key = ReadElementKey(3, keep: true);
            SkipWs();
            if (key is string k && allowed.Contains(k) && Peek() != '{')
            {
                var v = ParseValue(3);
                if (v is not null) row[k] = v;
            }
            else DiscardValue(3);
            if (!NextElement()) return row;
        }
    }

    /// <summary>
    /// Globalens tabell (nivå 1): bara fälten i <paramref name="fields"/> läses in (till <paramref name="found"/>),
    /// allt annat kasseras.
    /// </summary>
    private void ParseOnlyFields(IReadOnlyDictionary<string, IReadOnlySet<string>?> fields, Dictionary<string, object?> found)
    {
        Expect('{');
        while (true)
        {
            SkipWs();
            if (Peek() == '}') { _p++; return; }
            object? key;
            if (Peek() == '[' && Peek(1) != '[' && Peek(1) != '=')
            {
                _p++;
                // Nyckeln på nivå 1 (t.ex. ["prices"]) behövs för jämförelsen – den behålls inte.
                key = ParseValue(1) ?? throw Error("nil-key");
                Expect(']');
                Expect('=');
            }
            else
            {
                int save = _p, saveLine = _line;
                var name = ReadName();
                SkipWs();
                if (name != null && name is not ("true" or "false" or "nil") && Peek() == '=' && Peek(1) != '=') { _p++; key = name; }
                else { _p = save; _line = saveLine; key = null; } // positionellt element: aldrig det sökta fältet
            }
            if (key is string k && fields.TryGetValue(k, out var rowKeys))
            {
                // 1.0.21: en nyckelmängd = radlista där bara de nycklarna behålls (ParseRowList).
                var value = rowKeys is null ? ParseValue(1) : ParseRowList(rowKeys);
                if (value is not null) found[k] = value;
            }
            else DiscardValue(1);
            if (!NextElement()) return;
        }
    }

    /// <summary>Parsar ett enskilt värde (t.ex. "{ a = 1 }").</summary>
    public static object? ParseValue(string source)
    {
        var p = new LuaParser(source);
        var v = p.ParseValue(0);
        p.SkipWs();
        if (!p.Eof) throw p.Error("trailing-text");
        return v;
    }

    internal static object NormalizeKey(object key) => key switch
    {
        int i => (long)i,
        double d when d == Math.Floor(d) && Math.Abs(d) < 9.0e15 => (long)d,
        _ => key,
    };

    private bool Eof => _p >= _s.Length;
    private char Peek(int o = 0) => _p + o < _s.Length ? _s[_p + o] : '\0';
    private LuaParseException Error(string msg) => new(msg, _line);

    private void Expect(char c)
    {
        SkipWs();
        if (Peek() != c) throw Error("expected-" + c);
        _p++;
    }

    private void SkipWs()
    {
        while (!Eof)
        {
            char c = _s[_p];
            if (c == '\n') { _line++; _p++; }
            else if (char.IsWhiteSpace(c)) _p++;
            else if (c == '-' && Peek(1) == '-')
            {
                _p += 2;
                int level = LongBracketLevel();
                if (level >= 0) ReadLongBracket(level);
                else while (!Eof && _s[_p] != '\n') _p++;
            }
            else break;
        }
    }

    private string? ReadName()
    {
        if (Eof) return null;
        char c = _s[_p];
        if (!(char.IsAsciiLetter(c) || c == '_')) return null;
        int start = _p;
        while (!Eof && (char.IsAsciiLetterOrDigit(_s[_p]) || _s[_p] == '_')) _p++;
        return _s[start.._p];
    }

    private object? ParseValue(int depth)
    {
        SkipWs();
        if (Eof) throw Error("expected-value");
        char c = Peek();
        if (c == '{') return ParseTable(depth + 1);
        if (c == '"' || c == '\'') return ReadQuoted();
        if (c == '[')
        {
            int level = LongBracketLevel();
            if (level < 0) throw Error("bad-long-string");
            return Finish(ReadLongBracket(level));
        }
        if (c == '-' || c == '.' || char.IsAsciiDigit(c)) return ReadNumber();
        var name = ReadName();
        return name switch
        {
            "true" => true,
            "false" => false,
            "nil" => null,
            null => throw Error("unexpected-char"),
            _ => throw Error("not-a-literal"),
        };
    }

    private LuaTable ParseTable(int depth)
    {
        if (depth > MaxDepth) throw Error("too-deep");
        Expect('{');
        var t = new LuaTable();
        long arrayIndex = 1;
        while (true)
        {
            SkipWs();
            if (Peek() == '}') { _p++; return t; }
            int fieldStart = _p;
            object? key;
            object? value;
            if (Peek() == '[' && Peek(1) != '[' && Peek(1) != '=')
            {
                _p++;
                key = ParseValue(depth) ?? throw Error("nil-key");
                Expect(']');
                Expect('=');
                value = ParseValue(depth);
            }
            else
            {
                int save = _p, saveLine = _line;
                var name = ReadName();
                SkipWs();
                if (name != null && name is not ("true" or "false" or "nil") && Peek() == '=' && Peek(1) != '=')
                {
                    _p++;
                    key = name;
                    value = ParseValue(depth);
                }
                else
                {
                    _p = save; _line = saveLine;
                    key = arrayIndex++;
                    value = ParseValue(depth);
                }
            }
            if (value is not null && !_discard)
            {
                t[key] = value;
                if (depth == 1) t.SourceLength[NormalizeKey(key)] = _p - fieldStart;
            }
            SkipWs();
            char sep = Peek();
            if (sep == ',' || sep == ';') { _p++; continue; }
            if (sep == '}') { _p++; return t; }
            throw Error("expected-separator");
        }
    }

    private object ReadNumber()
    {
        int start = _p;
        bool neg = false;
        if (Peek() == '-') { neg = true; _p++; SkipWs(); }
        if (Peek() == '0' && (Peek(1) == 'x' || Peek(1) == 'X'))
        {
            _p += 2;
            int hs = _p;
            while (!Eof && char.IsAsciiHexDigit(_s[_p])) _p++;
            if (_p == hs) throw Error("bad-hex");
            // 1.0.12: fler än 16 hexsiffror gav OverflowException, som ingen anropare fångade.
            if (!long.TryParse(_s[hs.._p], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hv)) throw Error("bad-hex");
            return neg ? -hv : hv;
        }
        int ns = _p;
        while (!Eof && (char.IsAsciiDigit(_s[_p]) || _s[_p] == '.')) _p++;
        if (!Eof && (_s[_p] == 'e' || _s[_p] == 'E'))
        {
            _p++;
            if (Peek() == '+' || Peek() == '-') _p++;
            while (!Eof && char.IsAsciiDigit(_s[_p])) _p++;
        }
        var text = _s[ns.._p];
        if (text.Length == 0) { _p = start; throw Error("bad-number"); }
        if (text is "inf" or "nan") throw Error("bad-number");
        if (!text.Contains('.') && !text.Contains('e') && !text.Contains('E')
            && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var l))
            return neg ? -l : l;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw Error("bad-number");
        return neg ? -d : d;
    }

    private string ReadQuoted()
    {
        char q = _s[_p++];
        var sb = _discard ? null : new StringBuilder(); // 1.0.20: kasseringsläget bygger ingen sträng
        while (true)
        {
            if (Eof) throw Error("unterminated-string");
            char c = _s[_p++];
            if (c == q) return sb is null ? "" : Finish(sb.ToString());
            if (c == '\n') throw Error("newline-in-string");
            if (c != '\\') { sb?.Append(c); continue; }
            if (Eof) throw Error("unterminated-string");
            char e = _s[_p++];
            switch (e)
            {
                case 'n': sb?.Append('\n'); break;
                case 't': sb?.Append('\t'); break;
                case 'r': sb?.Append('\r'); break;
                case 'a': sb?.Append('\a'); break;
                case 'b': sb?.Append('\b'); break;
                case 'f': sb?.Append('\f'); break;
                case 'v': sb?.Append('\v'); break;
                case '\\': sb?.Append('\\'); break;
                case '"': sb?.Append('"'); break;
                case '\'': sb?.Append('\''); break;
                case '\n': sb?.Append('\n'); _line++; break;
                case '\r': sb?.Append('\n'); if (Peek() == '\n') _p++; _line++; break;
                case 'x':
                {
                    if (!char.IsAsciiHexDigit(Peek()) || !char.IsAsciiHexDigit(Peek(1))) throw Error("bad-x-escape");
                    sb?.Append((char)Convert.ToInt32(_s.Substring(_p, 2), 16));
                    _p += 2;
                    break;
                }
                case 'z':
                    while (!Eof && char.IsWhiteSpace(_s[_p])) { if (_s[_p] == '\n') _line++; _p++; }
                    break;
                case 'u':
                {
                    if (Peek() != '{') throw Error("bad-u-escape");
                    int end = _s.IndexOf('}', _p);
                    if (end < 0) throw Error("bad-u-escape");
                    // 1.0.12: tomt, för långt, ogiltigt eller surrogat-värde gav undantag som ingen anropare fångade.
                    var hex = _s.Substring(_p + 1, end - _p - 1);
                    if (hex.Length is 0 or > 8 || !hex.All(char.IsAsciiHexDigit)
                        || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp)
                        || cp < 0 || cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF))
                        throw Error("bad-u-escape");
                    var ch = char.ConvertFromUtf32(cp);
                    // Bytläge: strängen är UTF-8-byte som Latin-1-tecken och avkodas i Finish – lägg in UTF-8-byte.
                    sb?.Append(_bytes ? Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(ch)) : ch);
                    _p = end + 1;
                    break;
                }
                default:
                    if (char.IsAsciiDigit(e))
                    {
                        int v = e - '0', n = 1;
                        while (n < 3 && char.IsAsciiDigit(Peek())) { v = v * 10 + (_s[_p++] - '0'); n++; }
                        if (v > 255) throw Error("bad-decimal-escape");
                        sb?.Append((char)v);
                    }
                    else throw Error("bad-escape");
                    break;
            }
        }
    }

    /// <summary>Om vi står på "[[" eller "[==[" returneras nivån (antal '='), annars -1. Flyttar inte positionen.</summary>
    private int LongBracketLevel()
    {
        if (Peek() != '[') return -1;
        int i = 1;
        while (Peek(i) == '=') i++;
        return Peek(i) == '[' ? i - 1 : -1;
    }

    private string ReadLongBracket(int level)
    {
        _p += level + 2;
        if (Peek() == '\r') _p++;
        if (Peek() == '\n') { _p++; _line++; }
        var close = "]" + new string('=', level) + "]";
        int end = _s.IndexOf(close, _p, StringComparison.Ordinal);
        if (end < 0) throw Error("unterminated-long-bracket");
        var text = _discard ? "" : _s[_p..end];
        foreach (var ch in _s.AsSpan(_p, end - _p)) if (ch == '\n') _line++;
        _p = end + close.Length;
        return text;
    }
}
