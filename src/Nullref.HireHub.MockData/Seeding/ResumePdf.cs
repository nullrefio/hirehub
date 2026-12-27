using System.Text;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Writes a small, valid, single-page PDF resume for an invented candidate - by hand (PDF 1.4,
/// Helvetica, one content stream), so the seeder needs no PDF library. Every page says "SAMPLE -
/// fictitious candidate generated for a demo" so it can never be mistaken for a real person's CV.
/// </summary>
public static class ResumePdf
{
    public static byte[] Build(Person person, DemoJob job, Rng rng)
    {
        var skills = string.Join(", ", rng.Sample(job.Skills, Math.Min(job.Skills.Count, 5)));
        var previous = rng.Pick(Pools.CurrentCompanies);
        var lines = new List<(int Size, string Text)>
        {
            (20, person.FullName),
            (10, $"{person.Email}  |  {person.Phone}"),
            (9, "SAMPLE - fictitious candidate generated for a HireHub demo"),
            (12, ""),
            (13, "Summary"),
            (10, $"{person.YearsExperience} years of experience, currently at {person.CurrentCompany}."),
            (10, $"Looking for a {job.Title} role."),
            (12, ""),
            (13, "Experience"),
            (11, $"{person.CurrentCompany} - {DateTime.UtcNow.Year - Math.Min(person.YearsExperience, 4)} to present"),
            (10, "- Led cross-functional projects from discovery to launch."),
            (10, "- Improved key team metrics quarter over quarter."),
            (11, $"{previous} - earlier role"),
            (10, "- Built and maintained core systems and processes."),
            (12, ""),
            (13, "Skills"),
            (10, skills),
            (12, ""),
            (13, "Education"),
            (10, "B.S., State University"),
        };

        var content = new StringBuilder("BT\n");
        var y = 770;
        foreach (var (size, text) in lines)
        {
            content.Append($"/F1 {size} Tf 1 0 0 1 60 {y} Tm ({Escape(text)}) Tj\n");
            y -= size + 8;
        }
        content.Append("ET\n");
        var stream = content.ToString();

        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static string Escape(string s)
    {
        // Helvetica/WinAnsi: keep to ASCII and escape PDF string delimiters.
        var ascii = new string(s.Select(c => c < 128 ? c : '?').ToArray());
        return ascii.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
    }
}
