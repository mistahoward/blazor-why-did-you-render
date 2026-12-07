// Blazor.WhyDidYouRender's browser console output. .NET sends render events here in batches, already
// worded by RenderEventFormatter; this file only draws them. The only words here are the [WhyDidYouRender]
// prefix and the table's column headings, which console.table takes from each row's property names. Every
// piece of text from .NET goes in as a %s argument, never as the format string itself, so a % in a value
// can't be read as a format code.
//
// The build compiles this to wwwroot/whydidyourender.js (see tsconfig.json), which ships as a static web
// asset. The interfaces below mirror the records in BrowserConsoleSink.cs, and BrowserScriptContractTests compares them.

/** One change shown under a render: a parameter or a tracked field, before and after. */
interface BrowserChange {
	kind: string;
	name: string;
	previous: string;
	current: string;
	note: string | null;
}

/** A line whose label is drawn in a quieter color than its text. */
interface BrowserLabeledText {
	label: string;
	text: string;
}

/** The names of .NET's RenderVerdict enum. They pick a color and are never shown. */
type RenderVerdict = "FirstRender" | "Necessary" | "Avoidable" | "Undetermined";

/** The names of .NET's RenderSeverity enum: a Warning is an avoidable or frequent render. */
type RenderSeverity = "Info" | "Warning";

/** One render, already worded by .NET. */
interface BrowserRenderMessage {
	title: string;
	verdict: RenderVerdict;
	verdictText: string;
	severity: RenderSeverity;
	timing: string | null;
	details: BrowserRenderDetails | null;
}

/** What's inside a render's group. At Minimal verbosity there's none, and the render is a single line. */
interface BrowserRenderDetails {
	headline: string;
	triggers: BrowserLabeledText | null;
	changes: BrowserChange[];
	moreChanges: string | null;
	tip: BrowserLabeledText | null;
	footer: string;
}

/** A warning about something a component did, apart from any one render, already worded by .NET. */
interface BrowserWarning {
	title: string;
	advice: string;
	footer: string;
}

/** One thing to draw: a render or a warning, never both. */
interface BrowserEntry {
	render: BrowserRenderMessage | null;
	warning: BrowserWarning | null;
}

/**
 * What one logBatch call receives: what to draw, in order, a note if any were dropped since the last batch got
 * through, and the note to show for one that can't be drawn.
 */
interface BrowserBatch {
	entries: BrowserEntry[];
	droppedNote: string | null;
	failureNote: string;
}

const prefixStyle = "color: #7c3aed; font-weight: bold";
const resetStyle = "";
const detailStyle = "color: #6b7280";
const verdictStyles: Readonly<Record<RenderVerdict, string>> = {
	FirstRender: "color: #6b7280",
	Necessary: "color: #059669; font-weight: bold",
	Avoidable: "color: #d97706; font-weight: bold",
	Undetermined: "color: #2563eb; font-weight: bold",
};

/**
 * Draws a batch in the order it happened: each warning as a console.warn, each render as one collapsed console
 * group. Then a note of any the library had to drop (while the browser was unreachable, or because too many
 * arrived at once). One that can't be drawn is noted in its place, and never stops the rest or fails the call,
 * which would turn browser output off.
 * @param json A serialized {@link BrowserBatch}.
 */
export function logBatch(json: string): void {
	const batch = JSON.parse(json) as BrowserBatch;
	for (const entry of batch.entries) {
		try {
			if (entry.warning) {
				warn(entry.warning);
			}

			if (entry.render) {
				draw(entry.render);
			}
		} catch (error) {
			note(`${batch.failureNote} ${describe(error)}`);
		}
	}

	if (batch.droppedNote) {
		note(batch.droppedNote);
	}
}

/** What was thrown, as text. Anything can be thrown, and some of it throws again when it's turned into a string. */
function describe(error: unknown): string {
	try {
		return String(error);
	} catch {
		return `[${typeof error}]`;
	}
}

/** Draws a note about the output itself. */
function note(text: string): void {
	try {
		console.warn("%c[WhyDidYouRender]%c %s", prefixStyle, resetStyle, text);
	} catch {
		// The page replaced console.warn with something that throws, so there's nowhere left to say it.
	}
}

/** Draws a warning as one console.warn: what happened, what to do instead, and whose session it was. */
function warn(warning: BrowserWarning): void {
	console.warn(
		"%c[WhyDidYouRender]%c %s\n%s\n%c%s",
		prefixStyle,
		resetStyle,
		warning.title,
		warning.advice,
		detailStyle,
		warning.footer,
	);
}

function draw(renderEvent: BrowserRenderMessage): void {
	const titleArguments: string[] = [
		"%c[WhyDidYouRender]%c %s %c%s%c%s",
		prefixStyle,
		resetStyle,
		renderEvent.title,
		verdictStyles[renderEvent.verdict],
		renderEvent.verdictText,
		detailStyle,
		renderEvent.timing ? ` ${renderEvent.timing}` : "",
	];

	// A console group has no level of its own. A browser that filters by level shows a group when something inside it
	// matches, so one warning inside is enough to keep the whole group.
	const writeAtSeverity = renderEvent.severity === "Warning" ? console.warn : console.log;
	const details = renderEvent.details;
	if (!details) {
		writeAtSeverity(...titleArguments);
		return;
	}

	console.groupCollapsed(...titleArguments);
	try {
		writeAtSeverity("%s", details.headline);
		if (details.triggers) {
			console.log("%c%s%c %s", detailStyle, details.triggers.label, resetStyle, details.triggers.text);
		}

		if (details.changes.length > 0) {
			console.table(
				details.changes.map((change) => ({
					kind: change.kind,
					name: change.name,
					before: change.previous,
					after: change.current,
					note: change.note ?? "",
				})),
			);
			if (details.moreChanges) {
				console.log("%c%s", detailStyle, details.moreChanges);
			}
		}

		if (details.tip) {
			console.info("%c%s%c %s", detailStyle, details.tip.label, resetStyle, details.tip.text);
		}

		console.log("%c%s", detailStyle, details.footer);
	} finally {
		console.groupEnd();
	}
}
