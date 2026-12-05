using System.Text;
using Application;
using Domain;
using Infrastructure.Storage;
using Shouldly;
using Xunit;

namespace Infrastructure.Tests;

public sealed class DocumentEncodingTests : IDisposable
{
    private const string Russian = "Кириллица: Ёжик, нефть, пласт, скважина";
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"Ёжик-{Guid.NewGuid():N}.md");
    private readonly FileDocumentStore _store = new();

    [Theory]
    [InlineData(LegacyEncoding.Windows1251)]
    [InlineData(LegacyEncoding.Cp866)]
    public async Task LegacyFile_PreviewsSameSnapshotAndSavesExactBytes(LegacyEncoding choice)
    {
        var codec = CodePagesEncodingProvider.Instance.GetEncoding((int)choice)!;
        var original = codec.GetBytes(Russian);
        await File.WriteAllBytesAsync(_path, original);
        var preview = (await _store.ReadAsync(_path)).ShouldBeOfType<LegacyEncodingPreview>();
        preview.Preview(choice).ShouldBe(Russian);
        var other = choice == LegacyEncoding.Cp866 ? LegacyEncoding.Windows1251 : LegacyEncoding.Cp866;
        preview.Preview(other).ShouldNotBe(Russian);
        await File.WriteAllTextAsync(_path, "Изменено в другой программе");
        var result = preview.Decode(choice);
        result.Document.Source.Text.ShouldBe(Russian);
        await _store.SaveEncodedAsync(_path, result.Document, result.Encoding);
        (await File.ReadAllBytesAsync(_path)).ShouldBe(original);
        var error = await Should.ThrowAsync<DocumentEncodingException>(() =>
            _store.SaveEncodedAsync(_path, new MarkdownDocument(Russian + " 😀"), result.Encoding));
        error.Message.ShouldContain("Сохранить как");
        (await File.ReadAllBytesAsync(_path)).ShouldBe(original);
    }

    [Theory]
    [InlineData(65001, true)]
    [InlineData(65001, false)]
    [InlineData(1200, true)]
    [InlineData(1201, true)]
    [InlineData(12000, true)]
    [InlineData(12001, true)]
    public async Task UnicodeInput_AutomaticallyOpensAndPreservesPreamble(int page, bool bom)
    {
        var encoding = Encoding.GetEncoding(page);
        var bytes = (bom ? encoding.GetPreamble() : []).Concat(encoding.GetBytes(Russian)).ToArray();
        await File.WriteAllBytesAsync(_path, bytes);
        var decoded = (await _store.ReadAsync(_path)).ShouldBeOfType<DecodedDocument>();
        decoded.Document.Source.Text.ShouldBe(Russian);
        decoded.Encoding.CodePage.ShouldBe(page);
        await _store.SaveEncodedAsync(_path, decoded.Document, decoded.Encoding);
        (await File.ReadAllBytesAsync(_path)).ShouldBe(bytes);
    }

    [Fact]
    public async Task ManualPreview_AllowsAmbiguousUtf8_AndKeepsLongAsciiHeaderOutOfBothSamples()
    {
        byte[] ambiguous = [0xD0, 0x90];
        await File.WriteAllBytesAsync(_path, ambiguous);
        (await _store.ReadAsync(_path)).ShouldBeOfType<DecodedDocument>().Document.Source.Text.ShouldBe("А");
        var manual = (await _store.ReadAsync(_path, showPreview: true)).ShouldBeOfType<LegacyEncodingPreview>();
        manual.Decode(LegacyEncoding.Windows1251).Document.Source.Text.ShouldNotBe("А");
        var bytes = CodePagesEncodingProvider.Instance.GetEncoding(866)!.GetBytes(new string('a', 25000) + Russian);
        var preview = new LegacyEncodingPreview(bytes);
        preview.Preview(LegacyEncoding.Cp866).ShouldContain(Russian);
        preview.Preview(LegacyEncoding.Cp866).Length.ShouldBeLessThan(4200);
    }

    public void Dispose() => File.Delete(_path);
}
