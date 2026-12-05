using Application;
using Domain;
using System.Security.AccessControl;
using Infrastructure.Storage;
using Shouldly;
using Xunit;

namespace Infrastructure.Tests;

/// <summary>
/// Tests for <see cref="FileDocumentStore"/>, the file-system adapter for <see cref="IDocumentStore"/>.
/// </summary>
public sealed class FileDocumentStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"lmde-{Guid.NewGuid():N}.md");
    private readonly IDocumentStore _store = new FileDocumentStore();

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsTheSourceText()
    {
        await _store.SaveAsync(_path, new MarkdownDocument("# Hello\n\nWorld."));

        var loaded = await _store.LoadAsync(_path);

        loaded.Source.Text.ShouldBe("# Hello\n\nWorld.");
    }

    [Fact]
    public async Task LoadAsync_GivenMissingFile_Throws()
    {
        await Should.ThrowAsync<FileNotFoundException>(() => _store.LoadAsync(_path));
    }

    [Fact]
    public async Task LoadAsync_DamagedUtf8WithBom_ReportsErrorInsteadOfReplacingText()
    {
        await File.WriteAllBytesAsync(_path, [0xEF, 0xBB, 0xBF, 0xD0]);
        await Should.ThrowAsync<IOException>(() => _store.LoadAsync(_path));
    }

    [Fact]
    public async Task SaveAsync_ReaderHoldingPreviousFile_SeesCompleteOldVersion()
    {
        await File.WriteAllTextAsync(_path, "Старая версия");
        using var snapshot = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        await _store.SaveAsync(_path, new MarkdownDocument("Новая версия"));
        using var previous = new StreamReader(snapshot);
        (await previous.ReadToEndAsync()).ShouldBe("Старая версия");
        (await File.ReadAllTextAsync(_path)).ShouldBe("Новая версия");
    }

    [Fact]
    public async Task Watcher_AtomicReplacementOfCyrillicContent_ReportsTheCommittedDocument()
    {
        await File.WriteAllTextAsync(_path, "До замены");
        using var watcher = new FileSystemDocumentWatcher();
        var changed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.Changed += (_, notification) => changed.TrySetResult(notification.Path);
        watcher.Watch(_path);
        await _store.SaveAsync(_path, new MarkdownDocument("После замены"));
        (await changed.Task.WaitAsync(TimeSpan.FromSeconds(8))).ShouldBe(_path);
        (await _store.LoadAsync(_path)).Source.Text.ShouldBe("После замены");
    }

    [Fact]
    public async Task SaveAsync_OnWindows_PreservesExistingDiscretionaryAcl()
    {
        if (!OperatingSystem.IsWindows()) return;
        await File.WriteAllTextAsync(_path, "Старый текст");
        var target = new FileInfo(_path);
        var permissions = target.GetAccessControl();
        permissions.SetAccessRuleProtection(isProtected: true, preserveInheritance: true);
        target.SetAccessControl(permissions);
        var expected = target.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        await _store.SaveAsync(_path, new MarkdownDocument("Новый текст"));
        target.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access).ShouldBe(expected);
    }

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }
}
