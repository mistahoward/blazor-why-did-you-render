-   **Three settings have new names that say what they do.** Switch to these in code and in `appsettings.json`:
    `AutoTrackSimpleTypes` is now `AutoTrackFields`, `DetectUnnecessaryRerenders` is now `DetectAvoidableRenders`, and
    `MaxParameterChangesToLog` is now `MaxChangesListed`. The old names still work until 5.0: they warn as `WDYR001` in
    code, and the app logs a startup warning when one of them changes a setting. If configuration has both names, the
    new one wins.
-   **`[StateTrackingOptions(AutoTrackSimpleTypes = ...)]` is `AutoTrackFields` now,** like the setting it overrides. The
    old name works until 5.0, and warns as `WDYR001`.
