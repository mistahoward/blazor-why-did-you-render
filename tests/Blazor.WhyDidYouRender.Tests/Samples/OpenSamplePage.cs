using System.Reflection;
using System.Threading.Channels;
using AngleSharp.Dom;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Samples;

/// <summary>What a page can quote from one report, worded by the formatter, and the log line it came with.</summary>
internal sealed record SampleReport(string LogLine, bool IsWarning, IReadOnlyList<string> Quotes);

/// <summary>
/// A sample page in bUnit, with the library registered like an app registers it. Each step returns the next report, so a
/// page that renders more or less often than its test expects fails it.
/// </summary>
internal sealed class OpenSamplePage : IAsyncDisposable
{
	private readonly BunitContext _context = new();
	private readonly Channel<SampleReport> _reports = Channel.CreateUnbounded<SampleReport>();
	private IRenderedComponent<DynamicComponent> _page = default!;

	public OpenSamplePage(Type page)
	{
		_context.Services.AddFakeLogging();
		_context.Services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Console);
		// After the library's own outputs, so a render's log line is already there when this one sees the render.
		_context.Services.AddSingleton<IRenderEventSink>(services => new ReportSink(
			_reports.Writer,
			services.GetRequiredService<FakeLogCollector>()
		));
		_context.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Open(page);
	}

	public string Text => _page.Find(".explain").TextContent;
	public bool HasExplanation => _page.FindAll(".explain").Count > 0;

	/// <summary>In reading order: everything in <c>em</c>, and each value change in <c>code</c>.</summary>
	public IReadOnlyList<string> Claims =>
		[
			.. _page
				.FindAll(".explain em, .explain code")
				.Where(element => element.LocalName == "em" || element.TextContent.Contains('→'))
				.Select(element => string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))),
		];

	/// <returns>The report of the page's own first render. Its children's are skipped.</returns>
	public SampleReport Open(Type page)
	{
		_page = _context.Render<DynamicComponent>(parameters => parameters.Add(p => p.Type, page));
		_reports.Reader.TryRead(out var firstRender);
		TakeUnread();
		return firstRender!;
	}

	public Task<SampleReport> ClickAsync(string button, int index = 0) =>
		ReportAfterAsync(_page.FindAll("button").Where(b => b.TextContent == button).ElementAt(index).ClickAsync());

	public Task<SampleReport> TickBoxAsync() => ReportAfterAsync(_page.Find("input[type=checkbox]").ChangeAsync(true));

	public Task<SampleReport> TypeAsync(string text) => ReportAfterAsync(_page.Find("input").InputAsync(text));

	private async Task<SampleReport> ReportAfterAsync(Task action)
	{
		await action;
		return await NextAsync();
	}

	/// <summary>Stops the page's own timer, forgets what it did by itself, and makes it fire once.</summary>
	public async Task<SampleReport> FireTimerAsync()
	{
		var page = _page.Instance.Instance!;
		var field = page.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Single(f => f.FieldType == typeof(Timer));
		var timer = (Timer)field.GetValue(page)!;
		// Change doesn't wait for a tick that has started but isn't on the dispatcher yet. That gap is microseconds, and
		// closing it takes the timer's private fields.
		timer.Change(Timeout.Infinite, Timeout.Infinite);
		await _page.InvokeAsync(() => { });
		TakeUnread();

		timer.Change(0, Timeout.Infinite);
		var report = await NextAsync();
		// Anything else this tick renders has to be there for the check on unread reports.
		await _page.InvokeAsync(() => { });
		return report;
	}

	public async Task<SampleReport> NextAsync() => await _reports.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));

	/// <summary>The log lines of the reports no step has returned.</summary>
	public IReadOnlyList<string> TakeUnread()
	{
		var unread = new List<string>();
		while (_reports.Reader.TryRead(out var report))
			unread.Add(report.LogLine);
		return unread;
	}

	public ValueTask DisposeAsync() => _context.DisposeAsync();

	private sealed class ReportSink(ChannelWriter<SampleReport> reports, FakeLogCollector log) : IRenderEventSink
	{
		public string Name => "sample page test";

		public bool IsEnabled(TrackingOptions options) => true;

		public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
		{
			var view = RenderEventFormatter.Format(renderEvent, options);
			var line = log.LatestRecord.Message;
			List<string> quotes = [view.Verdict, view.Headline, string.Join(", ", view.Triggers)];
			quotes.AddRange(view.Changes.Select(change => $"{change.Previous} → {change.Current}"));
			quotes.AddRange(view.Changes.Select(change => change.Note).Append(view.Frequency).OfType<string>());
			// The log line's own "verdict — why", between the render's title and what asked for it.
			quotes.Add(line.Replace($"{view.Title}: ", "").Split(" [")[0]);
			reports.TryWrite(new(line, view.Severity == RenderSeverity.Warning, quotes));
		}

		public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options) =>
			reports.TryWrite(new(log.LatestRecord.Message, IsWarning: true, [RenderEventFormatter.FormatWarning(warning).Title]));
	}
}
