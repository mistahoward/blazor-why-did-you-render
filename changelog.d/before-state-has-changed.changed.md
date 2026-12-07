-   **If you tried a 4.0 preview and host your own `ComponentRenderTracker`, two methods have new names:**
    `OnStateHasChanged()` is `BeforeStateHasChanged()`, and `OnStateHasChangedIntentionally()` is
    `BeforeStateHasChangedIntentionally()`. They do the same as before, and the names now say when to call them: right
    before your own `StateHasChanged()`. Rename the calls; the old names are gone. Components that inherit
    `TrackedComponentBase` need no change.
