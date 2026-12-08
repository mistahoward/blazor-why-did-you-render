using System.Reflection;
using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tests.Tracking;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blazor.WhyDidYouRender.Tests;

/// <summary>
/// People build dashboards from the telemetry names in the docs. These tests fail when docs/output.md's tag table and
/// what's recorded differ, or when the migration guide sends someone to a name that doesn't exist.
/// </summary>
[Collection(SharedGlobalStateCollection.Name)]
public partial class OutputDocsTests
{
	/// <summary>Tags whose values depend on the app, so there's no list to compare.</summary>
	private static readonly string[] _openTags =
	[
		WhyDidYouRenderTelemetry.ComponentTag,
		WhyDidYouRenderTelemetry.RenderNumberTag,
		WhyDidYouRenderTelemetry.SessionTag,
	];

	private static readonly Dictionary<string, string> _telemetryConstants = typeof(WhyDidYouRenderTelemetry)
		.GetFields(BindingFlags.Public | BindingFlags.Static)
		.ToDictionary(field => field.Name, field => (string)field.GetRawConstantValue()!);

	[Fact]
	public void The_output_doc_lists_every_tag_with_its_constant()
	{
		var tags = _telemetryConstants.Where(constant => constant.Key.EndsWith("Tag", StringComparison.Ordinal));

		Assert.Equal(tags.Select(tag => (tag.Value, tag.Key)).Order(), DocumentedTags().Select(row => (row.Tag, row.Constant)).Order());
	}

	[Fact]
	public void The_output_doc_lists_every_value_of_each_tag_that_has_a_fixed_set()
	{
		var documented = DocumentedTags()
			.Where(row => !_openTags.Contains(row.Tag))
			.SelectMany(row => InlineCode().Matches(row.Value).Select(value => (row.Tag, value.Groups["code"].Value)));

		Assert.Equal(RecordedTagValues().Order(), documented.Order());
	}

	[Fact]
	public void The_output_doc_lists_every_event_id_with_its_level_and_mentions_no_other()
	{
		// 2199 is for a kind of warning without an id of its own, and there's none.
		var logged = typeof(LogMessages)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Select(method => method.GetCustomAttribute<LoggerMessageAttribute>())
			.OfType<LoggerMessageAttribute>()
			.Where(message => message.EventId != 2199)
			.Select(message => (Id: $"{message.EventId}", Level: message.EventId == 2000 ? "Information or Warning" : $"{message.Level}"))
			.ToList();
		var page = RepositoryFiles.Read("docs", "output.md");

		Assert.Equal(logged.Order(), EventRow().Matches(page).Select(row => (row.Groups["id"].Value, row.Groups["level"].Value)).Order());
		Assert.Superset(MentionedEventId().Matches(page).Select(id => id.Value).ToHashSet(), logged.Select(l => l.Id).ToHashSet());
	}

	[Theory]
	[InlineData(1, "`…and 2 more`", "` and 2 more`")]
	[InlineData(0, "`3 parameters or fields not listed`", "`3 parameters or fields not listed`")]
	public void The_output_doc_quotes_the_lines_that_count_what_is_not_listed(int limit, string inTheBrowser, string inTheLog)
	{
		var options = TestTrackingOptions.Default with { MaxChangesListed = limit, Verbosity = TrackingVerbosity.Verbose };
		var view = RenderEventFormatter.Format(Renders.Create(stateChanges: [new("_a", 0, 1), new("_b", 0, 1), new("_c", 0, 1)]), options);
		var page = RepositoryFiles.Read("docs", "output.md");

		Assert.Equal(inTheBrowser.Trim('`'), RenderEventFormatter.FormatMoreChanges(view));
		Assert.EndsWith(inTheLog.Trim('`'), view.Details);
		Assert.Contains(inTheBrowser, page);
		Assert.Contains(inTheLog, page);
	}

	[Fact]
	public void The_output_doc_explains_what_can_follow_the_name_of_what_asked_for_a_render()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Form>(parameters => parameters.Add(form => form.Name, "a"));

		cut.Find("#save").Click();
		cut.InvokeAsync(cut.Instance.Saved.SetResult);
		cut.WaitForState(() => tracking.EventsFor<Form>().Count == 3);
		cut.Find("#reset").Click();
		cut.Find("#inline").Click();

		string[] expected =
		[
			"parameters set (1)",
			"event: SaveAsync",
			"event: SaveAsync (after await)",
			"event: lambda in OnInitialized",
			"event: inline lambda",
		];
		Assert.Equal(expected, tracking.EventsFor<Form>().SelectMany(RenderEventFormatter.DescribeTriggers));
		var page = RepositoryFiles.Read("docs", "output.md");
		Assert.All(expected, trigger => Assert.Contains($"`{trigger}`", page));
	}

	private sealed class Form : TrackedComponentBase
	{
		private Action _reset = () => { };
		private int _resets;

		[Parameter]
		public string Name { get; set; } = "";

		public TaskCompletionSource Saved { get; } = new();

		protected override void OnInitialized() => _reset = () => _resets++;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			AddButton(builder, "save", EventCallback.Factory.Create(this, SaveAsync));
			AddButton(builder, "reset", EventCallback.Factory.Create(this, _reset));
			AddButton(builder, "inline", EventCallback.Factory.Create(this, () => _resets++));
		}

		private static void AddButton(RenderTreeBuilder builder, string id, EventCallback onClick)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "id", id);
			builder.AddAttribute(2, "onclick", onClick);
			builder.CloseElement();
		}

		private Task SaveAsync() => Saved.Task;
	}

	[Fact]
	public void Every_telemetry_name_in_the_migration_guide_exists()
	{
		var names = TelemetryName().Matches(RepositoryFiles.Read("docs", "migrating-to-v4.md")).Select(match => match.Value).ToList();

		Assert.NotEmpty(names);
		Assert.All(names, name => Assert.Contains(name, _telemetryConstants.Values));
	}

	[Fact]
	public void The_migration_guide_lists_the_fields_of_a_render_log_entry()
	{
		var (factory, logs) = CollectedLogs.Create();
		new LoggerSink(factory).Write(Renders.Create(), new FakeSession("s"), TestTrackingOptions.Default);
		var fields = Assert.Single(logs.GetSnapshot()).StructuredState!.Select(field => field.Key).Where(key => key != "{OriginalFormat}");

		var documented = LogFields().Match(RepositoryFiles.Read("docs", "migrating-to-v4.md")).Value;
		Assert.Equal(fields, InlineCode().Matches(documented).Select(field => field.Groups["code"].Value));
	}

	/// <summary>Every tag value the metrics get, from every verdict with every mix of causes, and every kind of warning.</summary>
	private static HashSet<(string Tag, string Value)> RecordedTagValues()
	{
		using var provider = new ServiceCollection().AddMetrics().BuildServiceProvider();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		using var warnings = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.WarningsInstrument);
		var options = TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry }, isBrowser: false);
		var sink = new TelemetrySink(meterFactory);
		bool[] either = [false, true];
		var causes =
			from parametersSet in either
			from hasEvent in either
			from stateHasChanged in either
			from lifecycle in either
			from intentional in either
			select new RenderTriggers(parametersSet, [], hasEvent ? ["Click"] : [], stateHasChanged ? 1 : 0, lifecycle)
			{
				IsIntentional = intentional,
			};

		foreach (var triggers in causes)
		foreach (var verdict in Enum.GetValues<RenderVerdict>())
			sink.Write(Renders.Create(verdict, triggers: triggers), new FakeSession("s"), options);
		foreach (var kind in Enum.GetValues<TrackingWarningKind>())
			sink.WriteWarning(Warnings.OffRendererThread() with { Kind = kind }, new FakeSession("s"), options);

		return
		[
			.. renders
				.GetMeasurementSnapshot()
				.Concat(warnings.GetMeasurementSnapshot())
				.SelectMany(measurement => measurement.Tags)
				.Where(tag => !_openTags.Contains(tag.Key))
				.Select(tag => (tag.Key, (string)tag.Value!)),
		];
	}

	private static List<(string Tag, string Constant, string Value)> DocumentedTags() =>
		[
			.. TagRow()
				.Matches(RepositoryFiles.Read("docs", "output.md"))
				.Select(row => (row.Groups["tag"].Value, row.Groups["constant"].Value, row.Groups["value"].Value)),
		];

	[GeneratedRegex(@"^\| `(?<tag>whydidyourender\.[^`]+)` \| `(?<constant>\w+)` \| [^|]+ \| (?<value>[^|]+) \|", RegexOptions.Multiline)]
	private static partial Regex TagRow();

	[GeneratedRegex(@"^\| (?<id>\d{4}) \| (?<level>[^|]+) \|", RegexOptions.Multiline)]
	private static partial Regex EventRow();

	[GeneratedRegex(@"(?<=\bevent\s+id\s(\d{4} or )?)\d{4}")]
	private static partial Regex MentionedEventId();

	[GeneratedRegex(@"(?<=the log fields are on the entry itself:)[^.]+")]
	private static partial Regex LogFields();

	[GeneratedRegex("`(?<code>[^`]+)`")]
	private static partial Regex InlineCode();

	[GeneratedRegex(@"(?<=`)(blazor\.)?whydidyourender\.[^`]+(?=`)")]
	private static partial Regex TelemetryName();
}
