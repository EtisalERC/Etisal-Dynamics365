using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace StorePortal.Reports;

/// <summary>Writes a one-sheet Excel workbook without extra packages.</summary>
public static class Xlsx
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // Cell styles in styles.xml.
    private const int Header = 1, Money = 2, Date = 3;

    public static byte[] Write(string sheetName, IReadOnlyList<ReportColumn> columns, IEnumerable<ReportRow> rows)
    {
        var sheet = new StringBuilder();
        sheet.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews><cols>""");
        for (var i = 0; i < columns.Count; i++)
        {
            var width = columns[i].Kind == ColumnKind.Text ? 24 : 15;
            sheet.Append(CultureInfo.InvariantCulture, $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{width}\" customWidth=\"1\"/>");
        }
        sheet.Append("</cols><sheetData><row>");
        foreach (var c in columns)
        {
            Text(sheet, c.Label, Header);
        }
        sheet.Append("</row>");

        foreach (var row in rows)
        {
            sheet.Append("<row>");
            foreach (var c in columns)
            {
                switch (c.Kind)
                {
                    case ColumnKind.Money:
                        Number(sheet, row.Number(c.Key), Money);
                        break;
                    case ColumnKind.Quantity:
                        Number(sheet, row.Number(c.Key), 0);
                        break;
                    case ColumnKind.Date when DateTime.TryParse(row.Text(c.Key), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date):
                        Number(sheet, (decimal)date.ToOADate(), Date);
                        break;
                    default:
                        Text(sheet, row.Text(c.Key), 0);
                        break;
                }
            }
            sheet.Append("</row>");
        }
        sheet.Append("</sheetData></worksheet>");

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Entry(zip, "[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
            Entry(zip, "_rels/.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Entry(zip, "xl/_rels/workbook.xml.rels", """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Entry(zip, "xl/workbook.xml", $"""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="{Escape(sheetName.Length > 31 ? sheetName[..31] : sheetName)}" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Entry(zip, "xl/styles.xml", """<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="1"><numFmt numFmtId="164" formatCode="yyyy\-mm\-dd"/></numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="4"><xf/><xf fontId="1" applyFont="1"/><xf numFmtId="4" applyNumberFormat="1"/><xf numFmtId="164" applyNumberFormat="1"/></cellXfs></styleSheet>""");
            Entry(zip, "xl/worksheets/sheet1.xml", sheet.ToString());
        }
        return stream.ToArray();
    }

    private static void Text(StringBuilder sheet, string value, int style) =>
        sheet.Append("<c t=\"inlineStr\" s=\"").Append(style).Append("\"><is><t xml:space=\"preserve\">").Append(Escape(value)).Append("</t></is></c>");

    private static void Number(StringBuilder sheet, decimal value, int style) =>
        sheet.Append("<c s=\"").Append(style).Append("\"><v>").Append(value.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");

    // XML does not allow control characters, not even escaped.
    private static string Escape(string value) =>
        SecurityElement.Escape(new string(value.Where(c => c >= ' ' && c < '\uFFFE').ToArray()));

    private static void Entry(ZipArchive zip, string name, string xml)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        writer.Write(xml);
    }
}
