using System.Globalization;
using Issun.Core;
using Issun.Core.Tests.Platform;

namespace Issun.Core.Tests;

public sealed class LogFileWriterTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    // xUnit makes a new instance for each test, so each test has a folder of its own.
    private readonly TempFolder _folder = new();
    private readonly string _path;

    public LogFileWriterTests() => _path = _folder.File("issun.log");

    public void Dispose() => _folder.Dispose();

    private LogFileWriter Writer(long maxBytes = LogFileWriter.DefaultMaxBytes) => new(_path, line => line.Full, maxBytes);

    private static bool Flush(LogFileWriter writer) => writer.Written().Wait(Patience);

    // As PowerShell's Get-Content reads it: sharing with the writer, which keeps the file open.
    // Lines end as the system's do, CRLF on Windows and LF on the Mac.
    private static string[] ReadLines(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void Lines_from_many_threads_all_reach_the_file_each_thread_in_its_own_order()
    {
        using var writer = Writer();

        Parallel.For(0, 8, t =>
        {
            for (var i = 0; i < 1000; i++)
                writer.Add($"t{t} {i}");
        });
        Assert.True(Flush(writer));

        var lines = ReadLines(_path);
        Assert.Equal(8000, lines.Length);
        for (var t = 0; t < 8; t++)
        {
            var mine = lines.Where(l => l.StartsWith($"t{t} ", StringComparison.Ordinal))
                .Select(l => int.Parse(l.Split(' ')[1], CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(Enumerable.Range(0, 1000), mine);
        }
    }

    [Fact]
    public void Dispose_writes_what_was_queued_before_it_returns()
    {
        var writer = Writer();
        writer.Add("one");
        writer.Add("two");

        writer.Dispose();

        Assert.Equal(["one", "two"], File.ReadAllLines(_path));
    }

    [Fact]
    public void A_full_file_moves_to_old_and_the_next_line_starts_a_new_one()
    {
        using var writer = Writer(maxBytes: 1000);

        // 98 characters and CRLF: 100 bytes a line. The eleventh line takes the
        // file past 1,000 bytes, so the twelfth starts a new file.
        for (var i = 1; i <= 15; i++)
            writer.Add(("line " + i.ToString("D2", CultureInfo.InvariantCulture)).PadRight(98, '.'));
        Assert.True(Flush(writer));

        var old = ReadLines(_path + ".old");
        var current = ReadLines(_path);
        Assert.Equal(11, old.Length);
        Assert.StartsWith("line 11", old[^1], StringComparison.Ordinal);
        Assert.Equal(4, current.Length);
        Assert.StartsWith("line 12", current[0], StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_already_full_when_the_writer_starts_moves_to_old_first()
    {
        File.WriteAllText(_path, new string('x', 2000));
        using var writer = Writer(maxBytes: 1000);

        writer.Add("first");
        Assert.True(Flush(writer));

        Assert.Equal(2000, new FileInfo(_path + ".old").Length);
        Assert.Equal(["first"], ReadLines(_path));
    }

#if WINDOWS
    // Windows only. The Mac has no append-only open, so its receiver is the
    // log's one writer (LogFileWriter.Open).
    [Fact]
    public void Two_writers_on_one_file_share_it_line_by_line()
    {
        // Two copies of Issun write the same log while a download installs
        // itself over a running copy. Each line must be written whole, and none
        // over another.
        using var a = Writer();
        using var b = Writer();

        Parallel.Invoke(
            () => { for (var i = 0; i < 2000; i++) a.Add("a " + i.ToString(CultureInfo.InvariantCulture)); },
            () => { for (var i = 0; i < 2000; i++) b.Add("b " + i.ToString(CultureInfo.InvariantCulture)); });
        Assert.True(Flush(a));
        Assert.True(Flush(b));

        var lines = ReadLines(_path);
        Assert.Equal(4000, lines.Length);
        Assert.Equal(Enumerable.Range(0, 2000).Select(i => "a " + i.ToString(CultureInfo.InvariantCulture)), lines.Where(l => l[0] == 'a'));
        Assert.Equal(Enumerable.Range(0, 2000).Select(i => "b " + i.ToString(CultureInfo.InvariantCulture)), lines.Where(l => l[0] == 'b'));
    }
#endif

    [Fact]
    public void Lines_that_cannot_be_written_are_counted_in_the_next_line_that_can()
    {
        using var writer = Writer();

        using (new FileStream(_path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            writer.Add("lost one");
            writer.Add("lost two");
            Assert.True(Flush(writer));
        }
        writer.Add("back");
        Assert.True(Flush(writer));

        var lines = ReadLines(_path);
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d  \[log\] 2 lines before this one couldn't be written to this file: ", lines[0]);
        Assert.Equal("back", lines[1]);
    }

    [Fact]
    public void A_stamp_is_in_invariant_culture_whatever_the_culture_is()
    {
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.DateTimeFormat.TimeSeparator = ".";
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = odd;
        try
        {
            Assert.Equal("2026-12-11T15:57:52  [init] issun", LogFileWriter.Stamp(new DateTime(2026, 12, 11, 15, 57, 52), "[init] issun"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
