-   **Tracking a render allocates less.** For a small component where nothing changed, about 40% less when it asked for
    the render itself and half as much when its parent did, measured on .NET 10 with no output listening.
