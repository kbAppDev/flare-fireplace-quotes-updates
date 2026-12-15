using ClosedXML.Excel;
using FlareQuotes.Core.Models;
using FlareQuotes.Infrastructure.Excel;
using Xunit;

namespace FlareQuotes.Tests.RegressionTests;

public sealed class PriceBookColumnTests
{
    [Fact]
    public async Task SparseHeadersKeepPhysicalPositionsAndClearBlankCellsBetweenRows()
    {
        var book = await ReadSheetAsync(sheet =>
        {
            sheet.Cell("B1").Value = " SKU ";
            sheet.Cell("D1").Value = "Description";
            sheet.Cell("F1").Value = " MSRP ";
            sheet.Cell("A2").Value = "unused";
            sheet.Cell("B2").Value = " DVFS70EH ";
            sheet.Cell("C2").Value = "separator";
            sheet.Cell("D2").Value = "Four-Sided";
            sheet.Cell("F2").Value = 39525.75m;
            sheet.Cell("F2").Style.NumberFormat.Format = "0";
            sheet.Cell("H2").Value = "trailing note";
            sheet.Cell("B3").Value = "DVFS50H";
        });

        Assert.Equal(2, book.Rows.Count);
        var first = book.Rows[0];
        Assert.Equal("DVFS70EH", first.Sku);
        Assert.Equal("Four-Sided", first.Description);
        Assert.Equal(39525.75m, first.Price);
        Assert.Equal(first.RawValues["Column6"], first.RawValues["MSRP"]);
        Assert.Equal("separator", first.RawValues["Column3"]);
        Assert.Equal("trailing note", first.RawValues["Column8"]);
        var second = book.Rows[1];
        Assert.Equal("DVFS50H", second.Sku);
        Assert.Empty(second.Description);
        Assert.Empty(second.RawValues["MSRP"]);
        Assert.Empty(second.RawValues["Column8"]);
        Assert.Null(second.Price);
    }

    [Fact]
    public async Task NamedHeadersCanOverridePositionalKeysWithoutChangingOtherAliases()
    {
        var book = await ReadSheetAsync(sheet =>
        {
            sheet.Cell("A1").Value = "Column2";
            sheet.Cell("B1").Value = "SKU";
            sheet.Cell("C1").Value = "Description";
            sheet.Cell("D1").Value = " description ";
            sheet.Cell("A2").Value = "named override";
            sheet.Cell("B2").Value = "DVFS50R";
            sheet.Cell("C2").Value = "first";
            sheet.Cell("D2").Value = "last";
        });

        var row = Assert.Single(book.Rows);
        Assert.Equal("named override", row.RawValues["Column2"]);
        Assert.Equal("DVFS50R", row.Sku);
        Assert.Equal("first", row.RawValues["Column3"]);
        Assert.Equal("last", row.Description);
    }

    [Fact]
    public async Task FirstMatchingPriceColumnWinsPerLabelWithFallbackByPriority()
    {
        var book = await ReadSheetAsync(sheet =>
        {
            sheet.Cell("A1").Value = "SKU";
            sheet.Cell("B1").Value = "List Price";
            sheet.Cell("C1").Value = "Price";
            sheet.Cell("D1").Value = " msrp ";
            sheet.Cell("E1").Value = "MSRP";
            for (var row = 2; row <= 4; row++)
            {
                sheet.Cell(row, 1).Value = $"TEST-{row}";
                sheet.Cell(row, 2).Value = 500m;
                sheet.Cell(row, 5).Value = "999";
            }
            sheet.Cell("C2").Value = 600m;
            sheet.Cell("D2").Value = 700m;
            sheet.Cell("C3").Value = "$1,234.56";
            sheet.Cell("D3").Value = "Unavailable";
        });

        Assert.Equal(3, book.Rows.Count);
        Assert.Equal(700m, book.Rows[0].Price);
        Assert.Equal("999", book.Rows[0].RawValues["MSRP"]);
        Assert.Equal(1234.56m, book.Rows[1].Price);
        Assert.Equal(500m, book.Rows[2].Price);
    }

    private static async Task<PriceBookWorkbook> ReadSheetAsync(Action<IXLWorksheet> configure)
    {
        var path = Path.Join(Path.GetTempPath(), $"flare-columns-{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var workbook = new XLWorkbook())
            {
                configure(workbook.AddWorksheet("Indoor Price Book"));
                workbook.SaveAs(path);
            }

            return await new ClosedXmlPriceBookService().LoadAsync(path, TestContext.Current.CancellationToken);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
