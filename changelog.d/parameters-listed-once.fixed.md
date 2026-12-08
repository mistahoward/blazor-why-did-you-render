-   **A base class's parameter isn't listed twice when the component uses its name again.** With a field or `new` property
    of the same name, or a `[TrackState]` override, a change from the parent was listed again as `CardBase.Title`, "set by the
    component". An entry that repeats the parent's change, with the same old and new value, is now left out. Copied
    collections and some structs can still be listed twice. Verdicts don't change.
