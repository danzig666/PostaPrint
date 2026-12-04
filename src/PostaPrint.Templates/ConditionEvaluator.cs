namespace PostaPrint.Templates;

/// <summary>
/// Egyszerű feltételnyelv a sablonelemek megjelenítéséhez:
///   azonosító            – igaz, ha az érték nem üres (és nem „0”/„false”)
///   !kifejezés           – tagadás
///   a &amp;&amp; b, a || b       – és / vagy (&amp;&amp; erősebb)
///   ( … )                – zárójelezés
///   kulcs == 'szöveg', kulcs != 'szöveg'
/// Üres feltétel = mindig igaz. Hibás feltétel: <see cref="ConditionSyntaxException"/>.
/// </summary>
public static class ConditionEvaluator
{
    public static bool Evaluate(string? condition, DocumentData data)
    {
        if (string.IsNullOrWhiteSpace(condition)) return true;
        var p = new Parser(condition, data);
        var r = p.ParseOr();
        p.SkipWs();
        if (!p.AtEnd) throw new ConditionSyntaxException($"Váratlan karakter a feltételben: „{condition[p.Pos..]}”");
        return r;
    }

    public static bool TryValidate(string? condition, out string error)
    {
        try
        {
            Evaluate(condition, new DocumentData());
            error = "";
            return true;
        }
        catch (ConditionSyntaxException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private sealed class Parser(string s, DocumentData d)
    {
        public int Pos;
        public bool AtEnd => Pos >= s.Length;

        public void SkipWs()
        {
            while (!AtEnd && char.IsWhiteSpace(s[Pos])) Pos++;
        }

        private bool Accept(string tok)
        {
            SkipWs();
            if (string.CompareOrdinal(s, Pos, tok, 0, tok.Length) == 0)
            {
                Pos += tok.Length;
                return true;
            }
            return false;
        }

        public bool ParseOr()
        {
            var v = ParseAnd();
            while (Accept("||")) v = ParseAnd() | v;
            return v;
        }

        private bool ParseAnd()
        {
            var v = ParseUnary();
            while (Accept("&&")) v = ParseUnary() & v;
            return v;
        }

        private bool ParseUnary()
        {
            SkipWs();
            if (!AtEnd && s[Pos] == '!' && (Pos + 1 >= s.Length || s[Pos + 1] != '='))
            {
                Pos++;
                return !ParseUnary();
            }
            if (Accept("("))
            {
                var v = ParseOr();
                if (!Accept(")")) throw new ConditionSyntaxException("Hiányzó záró zárójel.");
                return v;
            }
            var id = ParseIdentifier();
            if (Accept("==")) return string.Equals(d[id], ParseLiteral(), StringComparison.OrdinalIgnoreCase);
            if (Accept("!=")) return !string.Equals(d[id], ParseLiteral(), StringComparison.OrdinalIgnoreCase);
            if (id.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (id.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            return DocumentData.IsTruthy(d[id]);
        }

        private string ParseIdentifier()
        {
            SkipWs();
            var start = Pos;
            while (!AtEnd && (char.IsLetterOrDigit(s[Pos]) || s[Pos] is '.' or '_')) Pos++;
            if (start == Pos) throw new ConditionSyntaxException($"Mezőnév hiányzik a(z) {start + 1}. pozíción.");
            return s[start..Pos];
        }

        private string ParseLiteral()
        {
            SkipWs();
            if (AtEnd) throw new ConditionSyntaxException("Hiányzó érték az összehasonlításban.");
            var q = s[Pos];
            if (q is '\'' or '"')
            {
                var end = s.IndexOf(q, Pos + 1);
                if (end < 0) throw new ConditionSyntaxException("Lezáratlan szöveg a feltételben.");
                var lit = s[(Pos + 1)..end];
                Pos = end + 1;
                return lit;
            }
            return ParseIdentifier();
        }
    }
}

public sealed class ConditionSyntaxException(string message) : Exception(message);
