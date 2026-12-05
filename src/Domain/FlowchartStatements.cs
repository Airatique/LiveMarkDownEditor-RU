namespace Domain;

/// <summary>Source spans exclude separators, indentation and comments. They always index the original text.</summary>
internal sealed record FlowchartStatement(int Start, string Text)
{
    internal int End => Start + Text.Length;
}

internal static class FlowchartStatements
{
    internal static List<FlowchartStatement> Read(string source)
    {
        var statements = new List<FlowchartStatement>();
        int start = SkipFrontMatter(source);
        var closers = new Stack<char>();
        bool quoted = false, pipe = false;
        for (int i = start; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '"') { quoted = !quoted; continue; }
            if (quoted) continue;
            if (closers.Count > 0 && c == closers.Peek()) { closers.Pop(); continue; }
            if (closers.Count == 0 && c == '|') { pipe = !pipe; continue; }
            if (pipe) continue;
            if (c is '[' or '{' or '(')
            {
                closers.Push(c == '[' ? ']' : c == '{' ? '}' : ')');
                continue;
            }
            if (closers.Count != 0) continue;
            if (c == '%' && source.AsSpan(i).StartsWith("%%"))
            {
                Add(start, i);
                if (source.AsSpan(i).StartsWith("%%{"))
                {
                    int close = source.IndexOf("}%%", i + 3, StringComparison.Ordinal);
                    i = close < 0 ? source.Length : close + 2;
                }
                else
                {
                    while (i + 1 < source.Length && source[i + 1] is not ('\r' or '\n')) i++;
                }
                start = Math.Min(i + 1, source.Length);
            }
            else if (c is '\r' or '\n' or ';')
            {
                Add(start, i);
                start = i + 1;
            }
        }
        Add(start, source.Length);
        return statements;

        void Add(int first, int end)
        {
            while (first < end && char.IsWhiteSpace(source[first])) first++;
            while (end > first && char.IsWhiteSpace(source[end - 1])) end--;
            if (first < end) statements.Add(new(first, source[first..end]));
        }
    }

    private static int SkipFrontMatter(string source)
    {
        int start = 0;
        while (start < source.Length && char.IsWhiteSpace(source[start])) start++;
        if (!source.AsSpan(start).StartsWith("---")) return 0;
        bool first = true;
        while (start < source.Length)
        {
            int end = start;
            while (end < source.Length && source[end] is not ('\n' or '\r')) end++;
            bool marker = source.AsSpan(start, end - start).Trim().SequenceEqual("---");
            if (first && !marker) return 0;
            if (!first && marker) return end;
            first = false;
            start = end;
            while (start < source.Length && source[start] is '\r' or '\n') start++;
        }
        return 0;
    }
}
