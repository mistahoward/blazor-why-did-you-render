// Blazor.WhyDidYouRender's browser console output. .NET sends render events here in batches, already
// worded by RenderEventFormatter; this file only draws them. Every piece of text from .NET goes in as a
// %s argument, never as the format string itself, so a % in a value can't be read as a format code.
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

/** One render, already worded by .NET. */
interface BrowserRenderMessage {
	title: string;
	verdict: string;
	headline: string;
	triggers: string[];
	changes: BrowserChange[];
	changesNotListed: number;
	tip: string | null;
	duration: string | null;
	frequency: string | null;
	session: string;
	renderer: string | null;
	minimal: boolean;
}

/** A warning about something a component did, apart from any one render, already worded by .NET. */
interface BrowserWarning {
	title: string;
	advice: string;
	session: string;
	renderer: string | null;
}

/** One thing to draw: a render or a warning, never both. */
interface BrowserEntry {
	render: BrowserRenderMessage | null;
	warning: BrowserWarning | null;
}

/** What one logBatch call receives: what to draw, in order, and how much was dropped since the last batch got through. */
interface BrowserBatch {
	entries: BrowserEntry[];
	dropped: number;
}

const prefixStyle = "color: #7c3aed; font-weight: bold";
const resetStyle = "";
const detailStyle = "color: #6b7280";
const verdictStyles: Readonly<Record<string, string>> = {
	"first render": "color: #6b7280",
	necessary: "color: #059669; font-weight: bold",
	avoidable: "color: #d97706; font-weight: bold",
	"can't tell": "color: #2563eb; font-weight: bold",
};

/**
 * Draws a batch in the order it happened: each warning as a console.warn, each render as one collapsed console
 * group. Then a note of any the library had to drop (while the browser was unreachable, or because too many
 * arrived at once).
 * @param json A serialized {@link BrowserBatch}.
 */
export function logBatch(json: string): void {
	const batch = JSON.parse(json) as BrowserBatch;
	for (const entry of batch.entries) {
		if (entry.warning) {
			warn(entry.warning);
		}

		if (entry.render) {
			draw(entry.render);
		}
	}

	if (batch.dropped > 0) {
		console.warn(
			"%c[WhyDidYouRender]%c %s",
			prefixStyle,
			resetStyle,
			`${batch.dropped} message(s) weren't shown: the browser couldn't be reached, or too many arrived at once.`,
		);
	}
}

/** Draws a warning as one console.warn: what happened, what to do instead, and whose session it was. */
function warn(warning: BrowserWarning): void {
	const footer = [`session ${warning.session}`, warning.renderer].filter(Boolean).join(" · ");
	console.warn(
		"%c[WhyDidYouRender]%c %s\n%s\n%c%s",
		prefixStyle,
		resetStyle,
		warning.title,
		warning.advice,
		detailStyle,
		footer,
	);
}

function draw(renderEvent: BrowserRenderMessage): void {
	const verdictStyle = verdictStyles[renderEvent.verdict] ?? resetStyle;
	const suffix = [renderEvent.duration, renderEvent.frequency].filter(Boolean).join(", ");
	const titleArguments: string[] = [
		"%c[WhyDidYouRender]%c %s %c%s%c%s",
		prefixStyle,
		resetStyle,
		renderEvent.title,
		verdictStyle,
		renderEvent.verdict,
		detailStyle,
		suffix ? ` (${suffix})` : "",
	];

	if (renderEvent.minimal) {
		console.log(...titleArguments);
		return;
	}

	console.groupCollapsed(...titleArguments);
	try {
		console.log("%s", renderEvent.headline);
		if (renderEvent.triggers.length > 0) {
			console.log("%cAsked for by:%c %s", detailStyle, resetStyle, renderEvent.triggers.join(", "));
		}

		if (renderEvent.changes.length > 0) {
			console.table(
				renderEvent.changes.map((change) => ({
					kind: change.kind,
					name: change.name,
					before: change.previous,
					after: change.current,
					note: change.note ?? "",
				})),
			);
			if (renderEvent.changesNotListed > 0) {
				console.log("%c%s", detailStyle, `…and ${renderEvent.changesNotListed} more`);
			}
		}

		if (renderEvent.tip) {
			console.info("%cTip:%c %s", detailStyle, resetStyle, renderEvent.tip);
		}

		const footer = [`session ${renderEvent.session}`, renderEvent.renderer].filter(Boolean).join(" · ");
		console.log("%c%s", detailStyle, footer);
	} finally {
		console.groupEnd();
	}
}
