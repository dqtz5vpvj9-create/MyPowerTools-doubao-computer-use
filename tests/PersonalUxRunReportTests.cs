using DoubaoAgent.Surface.Services;
using Xunit;

namespace PersonalUx.Tests;

public sealed class PersonalUxRunReportTests
{
    [Fact]
    public void Unverified_snapshot_preserves_preference_and_blocks_task_execution()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var service = new DoubaoAgentToolService(runtimeRoot: root.FullName,
                settingsFilePath: Path.Combine(root.FullName, "settings.json"), secretFilePath: Path.Combine(root.FullName, "secret"));
            service.Session.AutoStartEnabled = true;
            var snapshot = service.CurrentSnapshot with { Security = DoubaoRuntimeSecurityState.Unverified(), IsRefreshing = false };
            using var model = new DoubaoAgent.Surface.ViewModels.DoubaoAgentViewModel(snapshot, service);
            Assert.False(model.CanRunTask);
            Assert.True(model.AutoStartEnabled);
            Assert.True(service.Session.AutoStartEnabled);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void Report_keeps_more_than_the_ui_window_in_chronological_order_and_uses_submitted_context()
    {
        var report = new DoubaoRunReport();
        report.Reset(new DoubaoAgentTaskRequest("original instruction", "submitted-model", "original system prompt"), DateTimeOffset.Parse("2026-09-05T10:00:00+09:00"));
        for (var i = 0; i < 100; i++) report.Add(Event($"event-{i:000}"));
        var text = report.CreateText("Complete", "10 seconds");
        Assert.Contains("Events observed: 100", text);
        Assert.Contains("submitted-model", text);
        Assert.Contains("original instruction", text);
        Assert.True(text.IndexOf("event-000", StringComparison.Ordinal) < text.IndexOf("event-099", StringComparison.Ordinal));
        Assert.DoesNotContain("raw-transport-payload", text);
        Assert.DoesNotContain("data:image", text);
        Assert.False(report.IsTruncated);
    }

    [Fact]
    public void Report_marks_truncation_and_reset_removes_previous_task()
    {
        var report = new DoubaoRunReport(80);
        report.Add(Event(new string('x', 300)));
        report.Add(Event("not retained"));
        Assert.True(report.IsTruncated);
        Assert.Contains("later event text is omitted", report.CreateText("Stopped", "1 second"));
        Assert.Equal(2, report.EventCount);
        report.Reset(new DoubaoAgentTaskRequest("new task", "new model", ""));
        Assert.Equal(0, report.EventCount);
        Assert.False(report.IsTruncated);
        Assert.DoesNotContain(new string('x', 20), report.CreateText("Ready", "0 seconds"));
    }

    [Fact]
    public async Task Terminal_event_finishes_even_when_more_bytes_follow()
    {
        using var stream = new MemoryStream("data: [DONE]\n\ndata: unexpected\n\n"u8.ToArray());
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await DoubaoAgentToolService.ReadTaskEventsAsync(stream,
            _ => throw new Exception("Event after terminal marker"), deadline, TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task Transport_comments_do_not_extend_task_progress_deadline()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        using var stream = new CommentStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DoubaoAgentToolService.ReadTaskEventsAsync(stream, _ => Task.CompletedTask, deadline, TimeSpan.FromMinutes(2))
                .WaitAsync(TimeSpan.FromSeconds(3)));
    }

    private sealed class CommentStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(10, cancellationToken);
            ": ping\n\n"u8.CopyTo(buffer.Span);
            return 8;
        }
    }

    private static DoubaoAgentTaskEvent Event(string detail) => new(
        DateTimeOffset.Parse("2026-09-05T10:01:00+09:00"), "agent_step", "Step", detail,
        "click", "data:image/png;base64,ignored", false, "raw-transport-payload");
}
