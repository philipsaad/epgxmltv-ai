using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using EpgXmlAi.Leagues;
using EpgXmlAi.Models;

namespace EpgXmlAi.Output;

public static class XmltvWriter
{
  public static async Task<(long RawBytes, string XmlPath, string GzPath)> WriteAsync(
      ILeagueProfile league,
      IReadOnlyList<ProgrammeInfo> programmes,
      string outputPath,
      CancellationToken ct = default)
  {
    var dir = Path.GetDirectoryName(outputPath);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

    static string FormatTime(DateTimeOffset utc) =>
        utc.ToUniversalTime().ToString("yyyyMMddHHmmss '+0000'", CultureInfo.InvariantCulture);

    static XElement LangElement(string name, string value) =>
        new(name, new XAttribute("lang", "en"), value);

    var tvElement = new XElement("tv",
        new XAttribute("date", FormatTime(DateTimeOffset.UtcNow)),
        new XAttribute("generator-info-name", league.GeneratorName),
        league.AllTeams.Values.OrderBy(t => t.DisplayName).Select(t =>
            new XElement("channel",
                new XAttribute("id", t.ChannelId),
                new XElement("display-name", t.DisplayName),
                new XElement("icon", new XAttribute("src", t.LogoUrl)))),
        programmes.Select(p =>
            new XElement("programme",
                new XAttribute("start", FormatTime(p.StartUtc)),
                new XAttribute("stop", FormatTime(p.StopUtc)),
                new XAttribute("channel", p.ChannelId),
                LangElement("title", p.Title),
                string.IsNullOrEmpty(p.SubTitle) ? null : LangElement("sub-title", p.SubTitle),
                LangElement("desc", p.Desc),
                p.Categories.Select(c => LangElement("category", c)),
                p.Keywords.Select(k => LangElement("keyword", k)),
                new XElement("language", "English"),
                new XElement("length", new XAttribute("units", "minutes"), p.LengthMinutes.ToString(CultureInfo.InvariantCulture)),
                new XElement("icon", new XAttribute("src", league.LeagueLogoUrl)),
                new XElement("country", p.Country),
                string.IsNullOrEmpty(p.EpisodeNum) ? null : new XElement("episode-num", new XAttribute("system", "onscreen"), p.EpisodeNum),
                new XElement("video",
                    new XElement("present", "yes"),
                    new XElement("colour", "yes"),
                    new XElement("aspect", "16:9"),
                    new XElement("quality", "HDTV")),
                new XElement("audio",
                    new XElement("present", "yes"),
                    new XElement("stereo", "stereo")),
                p.IsPremiere ? new XElement("premiere", string.Empty) : null,
                p.IsNew ? new XElement("new", string.Empty) : null,
                new XElement("live", string.Empty),
                new XElement("star-rating", new XElement("value", $"{p.StarRating}/5")))));

    var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), tvElement);
    using var ms = new MemoryStream();
    var settings = new XmlWriterSettings
    {
      Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
      Indent = true,
      NewLineChars = "\n"
    };
    using (var writer = XmlWriter.Create(ms, settings))
    {
      doc.WriteTo(writer);
      writer.Flush();
    }

    var bytes = ms.ToArray();
    await File.WriteAllBytesAsync(outputPath, bytes, ct);

    var gzPath = outputPath + ".gz";
    await using var gzFs = new FileStream(gzPath, FileMode.Create, FileAccess.Write);
    await using var gz = new GZipStream(gzFs, CompressionLevel.Optimal);
    await gz.WriteAsync(bytes, ct);

    return (bytes.Length, outputPath, gzPath);
  }
}
