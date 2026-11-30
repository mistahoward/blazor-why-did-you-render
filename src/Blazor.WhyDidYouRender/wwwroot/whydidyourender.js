// Blazor.WhyDidYouRender's browser console output. .NET sends render events here in batches, already
// worded by RenderEventFormatter; this file only draws them. Every piece of text from .NET goes in as a
// %s argument, never as the format string itself, so a % in a value can't be read as a format code.

const prefixStyle = "color: #7c3aed; font-weight: bold";
const resetStyle = "";
const verdictStyles = {
	"first render": "color: #6b7280",
	necessary: "color: #059669; font-weight: bold",
	avoidable: "color: #d97706; font-weight: bold",
	"can't tell": "color: #2563eb; font-weight: bold",
};
const detailStyle = "color: #6b7280";

/**
 * Draws a batch of render events, each as one collapsed console group, then notes any events the
 * library had to drop (while the browser was unreachable, or because too many arrived at once).
 * @param {string} json A serialized batch: { events: [...], dropped: number }.
 */
export function logBatch(json) {
	const batch = JSON.parse(json);
	for (const renderEvent of batch.events) {
		draw(renderEvent);
	}
	if (batch.dropped > 0) {
		console.warn("%c[WhyDidYouRender]%c %s", prefixStyle, resetStyle, `${batch.dropped} render event(s) weren't shown: the browser couldn't be reached, or too many arrived at once.`);
	}
}

function draw(renderEvent) {
	const verdictStyle = verdictStyles[renderEvent.verdict] ?? resetStyle;
	const suffix = [renderEvent.duration, renderEvent.frequency].filter(Boolean).join(", ");
	const titleArguments = [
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
			console.table(renderEvent.changes.map(change => ({
				kind: change.kind,
				name: change.name,
				before: change.previous,
				after: change.current,
				note: change.note ?? "",
			})));
			if (renderEvent.changesNotListed > 0) {
				console.log("%c%s", detailStyle, `…and ${renderEvent.changesNotListed} more`);
			}
		}
		if (renderEvent.tip) {
			console.info("%cTip:%c %s", detailStyle, resetStyle, renderEvent.tip);
		}
		console.log("%c%s", detailStyle, [`session ${renderEvent.session}`, renderEvent.renderer].filter(Boolean).join(" · "));
	} finally {
		console.groupEnd();
	}
}
