-   **`Blazor.WhyDidYouRender` is marked trimmable.** A trimmed publish, the default for WebAssembly, now trims the library
    too, and shows no trim warnings from it. Native AOT isn't supported: tracking stays off there. If your tracked components
    or their base classes are in a library, or you publish with `TrimMode` `full`, a `[TrackState]` property that no code reads
    can be trimmed away, and a render called avoidable that wasn't.
    [The docs](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/how-it-works.md#trimmed-apps-and-native-aot)
    say when, and how to keep it.
