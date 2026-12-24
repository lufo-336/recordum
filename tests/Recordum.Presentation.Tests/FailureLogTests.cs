using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace Recordum.Presentation.Tests;

public class FailureLogTests
{
    [Fact]
    public void The_same_failure_is_written_once_a_minute_and_a_different_one_at_once()
    {
        var now = 0L;
        var throttle = new FailureThrottle(() => now);
        var full = new IOException("disco pieno");

        throttle.Allows("bozza", full).Should().BeTrue();
        now = 59_000;
        throttle.Allows("bozza", new IOException("disco pieno")).Should().BeFalse("un guasto a ogni tasto riempirebbe il disco");
        throttle.Allows("nota", full).Should().BeTrue();
        throttle.Allows("bozza", new IOException("file occupato")).Should().BeTrue();
        throttle.Allows("bozza", new InvalidOperationException("disco pieno")).Should().BeTrue();
        now = 60_000;
        throttle.Allows("bozza", full).Should().BeTrue("se continua, si vede che continua");
    }

    [Fact]
    public void What_was_cancelled_did_not_fail() =>
        new FailureThrottle(() => 0).Allows("rilettura", new TaskCanceledException()).Should().BeFalse();

    [Fact]
    public void Failures_that_are_never_the_same_do_not_pile_up_in_memory()
    {
        var throttle = new FailureThrottle(() => 0);
        throttle.Allows("primo", new IOException()).Should().BeTrue();
        for (var i = 0; i < 200; i++) throttle.Allows("lettura", new IOException($"riga {i}")).Should().BeTrue();

        throttle.Allows("primo", new IOException()).Should().BeTrue("dimenticarne uno costa al più una riga ripetuta");
    }

    /// <summary>In una versione installata <c>Debug.WriteLine</c> non esiste, e <c>Trace</c> non lo ascolta nessuno.</summary>
    [Fact]
    public void Nothing_in_src_reports_a_failure_where_nobody_can_read_it()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Recordum.slnx"))) root = root.Parent;
        var src = Path.Combine(root!.FullName, "src");
        var sep = Path.DirectorySeparatorChar;

        var files = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal)).ToList();
        var muted = files.SelectMany(f => File.ReadLines(f).Select((line, i) => (Line: line, At: $"{Path.GetRelativePath(src, f)}:{i + 1}")))
            .Where(l => Regex.IsMatch(l.Line, @"\b(Debug|Trace)\.(Write|Trace)\w*\(")).Select(l => l.At);

        files.Should().HaveCountGreaterThan(300, "senza file la prova non dice niente");
        muted.Should().BeEmpty("un guasto assorbito passa da FailureLog.Write");
    }
}
