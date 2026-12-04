using System.Globalization;
using System.Text;

namespace QuettaRide;

public static class LetterPdf
{
    public static byte[] Build(string title, string subtitle, IReadOnlyList<string> headings, IReadOnlyList<string[]> rows, string office, string phone, string site)
    {
        var flat = Expand(headings, rows);
        var pages = new List<string>();
        int per = 26;
        int count = Math.Max(1, (int)Math.Ceiling(flat.Count / (double)per));
        for (int page = 0; page < count; page++)
        {
            var slice = flat.Skip(page * per).Take(per).ToArray();
            pages.Add(Page(title, subtitle, headings, slice, office, phone, site, page + 1, count));
        }
        return Assemble(pages);
    }

    static List<string[]> Expand(IReadOnlyList<string> headings, IReadOnlyList<string[]> rows)
    {
        int cols = Math.Max(1, headings.Count);
        int width = cols <= 2 ? 78 : cols <= 4 ? 28 : 16;
        var expanded = new List<string[]>();
        foreach (var row in rows)
        {
            var lines = new List<string>[cols];
            int max = 1;
            for (int i = 0; i < cols; i++)
            {
                var cell = i < row.Length ? row[i] ?? "" : "";
                lines[i] = Wrap(cell, width);
                max = Math.Max(max, lines[i].Count);
            }
            for (int line = 0; line < max; line++)
            {
                var slice = new string[cols];
                for (int i = 0; i < cols; i++) slice[i] = line < lines[i].Count ? lines[i][line] : "";
                expanded.Add(slice);
            }
        }
        return expanded;
    }

    static List<string> Wrap(string value, int width)
    {
        var clean = new string(value.Select(c => c is '\n' or '\r' or '\t' ? ' ' : c).ToArray()).Trim();
        var lines = new List<string>();
        for (int i = 0; i < clean.Length; i += width)
            lines.Add(clean.Substring(i, Math.Min(width, clean.Length - i)));
        if (lines.Count == 0) lines.Add("");
        return lines;
    }

    static string Page(string title, string subtitle, IReadOnlyList<string> headings, IReadOnlyList<string[]> rows, string office, string phone, string site, int page, int pages)
    {
        var b = new StringBuilder();
        b.Append("0.08 0.32 0.18 RG 1.1 w 28 28 539 786 re S\n");
        b.Append("0.08 0.45 0.28 rg 36 790 523 28 re f\n");
        b.Append("1 1 1 rg\n");
        Text(b, 48, 798, 14, Clean(string.IsNullOrWhiteSpace(office) ? "Quetta Ride" : office));
        b.Append("0.93 0.95 0.93 rg\n");
        Text(b, 150, 430, 46, "QUETTA RIDE");
        b.Append("0.09 0.16 0.13 rg\n");
        Text(b, 40, 760, 16, Clean(title));
        Text(b, 40, 742, 10, Clean(subtitle));
        Text(b, 40, 726, 9, Clean((string.IsNullOrWhiteSpace(phone) ? "" : "Tel " + phone + "  ") + site));
        float y = 700;
        int cols = Math.Max(1, headings.Count);
        float width = 515f / cols;
        b.Append("0.90 0.95 0.91 rg 36 " + (y - 4).ToString("0", CultureInfo.InvariantCulture) + " 523 16 re f\n0.09 0.16 0.13 rg\n");
        for (int i = 0; i < cols; i++) Text(b, 40 + i * width, y, 8, Clean(headings[i]));
        y -= 18;
        foreach (var row in rows)
        {
            for (int i = 0; i < cols; i++)
            {
                var cell = i < row.Length ? row[i] : "";
                Text(b, 40 + i * width, y, 8, Clean(cell));
            }
            y -= 16;
        }
        if (rows.Count == 0) Text(b, 40, y, 10, "No rows in this report.");
        Text(b, 40, 36, 8, Clean(site));
        Text(b, 470, 36, 8, "Page " + page + " / " + pages);
        return b.ToString();
    }

    static void Text(StringBuilder b, float x, float y, int size, string text)
    {
        b.Append("BT /F1 ").Append(size).Append(" Tf ")
            .Append(x.ToString("0.0", CultureInfo.InvariantCulture)).Append(' ')
            .Append(y.ToString("0.0", CultureInfo.InvariantCulture)).Append(" Td (")
            .Append(text).Append(") Tj ET\n");
    }

    static string Clean(string value)
    {
        var b = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c is '(' or ')' or '\\') b.Append('\\').Append(c);
            else if (c is >= ' ' and <= '~') b.Append(c);
            else if (c is '\n' or '\r' or '\t') b.Append(' ');
        }
        return b.ToString();
    }

    static byte[] Assemble(List<string> pages)
    {
        var objects = new List<byte[]>();
        void Add(string text) => objects.Add(Encoding.ASCII.GetBytes(text));
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        var kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => (3 + i * 2) + " 0 R"));
        Add($"<< /Type /Pages /Count {pages.Count} /Kids [{kids}] >>");
        for (int i = 0; i < pages.Count; i++)
        {
            var contentId = 4 + i * 2;
            Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents {contentId} 0 R /Resources << /Font << /F1 {3 + pages.Count * 2} 0 R >> >> >>");
            var stream = Encoding.ASCII.GetBytes(pages[i]);
            Add($"<< /Length {stream.Length} >>\nstream\n{pages[i]}endstream");
        }
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        using var doc = new MemoryStream();
        void Write(string s) => doc.Write(Encoding.ASCII.GetBytes(s));
        Write("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(doc.Position);
            Write((i + 1) + " 0 obj\n");
            doc.Write(objects[i]);
            Write("\nendobj\n");
        }
        long xref = doc.Position;
        Write("xref\n0 " + (objects.Count + 1) + "\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("0000000000") + " 00000 n \n");
        Write("trailer << /Size " + (objects.Count + 1) + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF");
        return doc.ToArray();
    }
}
