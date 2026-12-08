-   **A base class's parameter isn't listed twice when the component uses its name again.** With a field or `new` property
    of the same name, or a `[TrackState]` override, a change from the parent was listed again as `CardBase.Title`, "set by the
    component". That entry is now left out when its old and new value are the same as the parent's. Copied collections,
    tuples and most other structs can still be listed twice. Verdicts don't change.
-   **A parameter with its own `get` and `set` isn't listed again with the field behind it.** When the parent changed a
    `[TrackState]` one, the output said "Text, Text and _text changed". Now it says "Text changed", if the field is named
    after the parameter (`_text` or `text`) and had the same old and new value, with the same exceptions.
