using System.Text;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Export;

/// <summary>Chunk 59c: the one CSV writer: file shape (UTF-8 BOM, CRLF, quoting), the formula-injection guard, typed cells and the size cap. No database.</summary>
public class CsvExportWriterTests
{
    private static string Text(byte[] bytes) => new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);

    private static byte[] Write(string[] headers, params object?[][] rows) => CsvExportWriter.Write(headers, rows.Select(r => (IReadOnlyList<object?>)r));

    [Fact]
    public void Write_StartsWithAUtf8ByteOrderMark_UsesCrlf_AndEndsEveryRecordWithOne()
    {
        var bytes = Write(["Name", "Count"], ["Ada", 3]);

        Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3).ToArray());
        Assert.Equal("Name,Count\r\nAda,3\r\n", Text(bytes));
    }

    [Fact]
    public void Write_KeepsNonAsciiTextAsUtf8()
        => Assert.Equal("Name\r\nZoë Núñez 李\r\n", Text(Write(["Name"], ["Zoë Núñez 李"])));

    [Fact]
    public void Write_QuotesCommasQuotesAndLineBreaks_ThroughCsvHelper()
        => Assert.Equal("A,B,C\r\n\"x, y\",\"say \"\"hi\"\"\",\"line1\r\nline2\"\r\n", Text(Write(["A", "B", "C"], ["x, y", "say \"hi\"", "line1\r\nline2"])));

    [Fact]
    public void Write_WithNoRows_IsJustTheHeader()
        => Assert.Equal("A,B\r\n", Text(Write(["A", "B"])));

    [Fact]
    public void Write_PadsAShortRow_AndIgnoresAnExtraCell()
        => Assert.Equal("A,B\r\n1,\r\n1,2\r\n", Text(Write(["A", "B"], [1], [1, 2, 3])));

    [Theory]
    [InlineData("=SUM(A1:A9)", "'=SUM(A1:A9)")]
    [InlineData("+1 555 0100", "'+1 555 0100")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("\tindented", "'\tindented")]
    [InlineData("\rcarriage", "'\rcarriage")]
    [InlineData("  =HYPERLINK(\"x\")", "'  =HYPERLINK(\"x\")")]
    [InlineData("Ada", "Ada")]
    [InlineData("O'Brien", "O'Brien")]
    [InlineData("a=b", "a=b")]
    [InlineData("'=x", "''=x")]
    [InlineData("'tis", "'tis")]
    [InlineData("", "")]
    public void Sanitize_PutsAQuoteInFrontOfOnlyTheTextsASpreadsheetWouldRun(string input, string expected)
        => Assert.Equal(expected, CsvExportWriter.Sanitize(input));

    [Fact]
    public void Sanitize_OfNull_IsEmpty()
        => Assert.Equal(string.Empty, CsvExportWriter.Sanitize(null));

    [Theory]
    [InlineData("=SUM(A1)")]
    [InlineData("+1 555 0100")]
    [InlineData("-3")]
    [InlineData("@x")]
    [InlineData("\tx")]
    [InlineData("  =x")]
    [InlineData("'=already quoted")]
    [InlineData("plain")]
    [InlineData("O'Brien")]
    [InlineData("'quoted")]
    public void Unsanitize_UndoesSanitize_ForAnyText(string original)
        => Assert.Equal(original, CsvExportWriter.Unsanitize(CsvExportWriter.Sanitize(original)));

    [Fact]
    public void Unsanitize_LeavesAnOrdinaryLeadingQuoteAlone()
        => Assert.Equal("'tis", CsvExportWriter.Unsanitize("'tis"));

    [Fact]
    public void Write_GuardsTextCells_IncludingHeaders_ButNotTypedNumbers()
    {
        var text = Text(Write(["=Field", "Delta"], ["=1+1", -5], ["+1 555", -2.5m], ["@x", -7L]));

        Assert.Equal("'=Field,Delta\r\n'=1+1,-5\r\n'+1 555,-2.5\r\n'@x,-7\r\n", text);
    }

    [Fact]
    public void FormatCell_WritesTypedValues_InTheInvariantCulture()
    {
        Assert.Equal(string.Empty, CsvExportWriter.FormatCell(null));
        Assert.Equal("Yes", CsvExportWriter.FormatCell(true));
        Assert.Equal("No", CsvExportWriter.FormatCell(false));
        Assert.Equal("2026-10-09", CsvExportWriter.FormatCell(new DateOnly(2026, 10, 9)));
        Assert.Equal("2026-10-09 14:05", CsvExportWriter.FormatCell(new DateTime(2026, 10, 9, 14, 5, 59, DateTimeKind.Utc)));
        Assert.Equal("1234567", CsvExportWriter.FormatCell(1234567));
        Assert.Equal("12.5", CsvExportWriter.FormatCell(12.5m));
        Assert.Equal("12", CsvExportWriter.FormatCell(12.0m));
        Assert.Equal("0.3333", CsvExportWriter.FormatCell(1.0 / 3.0));
    }

    [Fact]
    public void FormatCell_WritesAnEnumAsItsDisplayName_ElseItsName()
    {
        Assert.Equal("Client reviewing", CsvExportWriter.FormatCell(SubmittalStatusConstants.ClientReviewing));
        Assert.Equal("Sent", CsvExportWriter.FormatCell(SubmittalStatusConstants.Sent));
        Assert.Equal("Funnel", CsvExportWriter.EnumLabel(TestPlain.Funnel));
    }

    private enum TestPlain { Funnel }

    [Fact]
    public void Percent_RoundsAFractionToOneDecimal_AndKeepsNull()
    {
        Assert.Equal(66.7m, CsvExportWriter.Percent(0.6667m));
        Assert.Equal(100m, CsvExportWriter.Percent(1m));
        Assert.Equal(0m, CsvExportWriter.Percent(0m));
        Assert.Null(CsvExportWriter.Percent(null));
    }

    [Fact]
    public void FileName_IsTheBaseNameAndTheUtcDate()
        => Assert.Equal("candidates-2026-10-09.csv", CsvExportWriter.FileName("candidates", new DateTime(2026, 10, 9, 23, 59, 0, DateTimeKind.Utc)));

    [Fact]
    public void Write_AtTheCap_Succeeds_AndOneRowOver_Is422ExportTooLarge()
    {
        var rows = (int count) => Enumerable.Range(0, count).Select(i => (IReadOnlyList<object?>)new object?[] { i });

        Assert.NotEmpty(CsvExportWriter.Write(["N"], rows(CsvExportWriter.MaxRows)));

        var error = Assert.Throws<CodedUnprocessableException>(() => CsvExportWriter.Write(["N"], rows(CsvExportWriter.MaxRows + 1)));
        Assert.Equal("export_too_large", error.Code);
    }
}
