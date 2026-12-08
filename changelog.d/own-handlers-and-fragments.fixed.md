-   **A component that replaces its own handler, `RenderFragment` or expression parameter is no longer called "avoidable".**
    The render that shows the new one is "necessary", and the parameter is marked "set by the component". A new
    `RenderFragment` for the same method is "can't tell", and so is any replaced one with `TrackParameterChanges` off. A
    component that leaves these parameters alone is judged as before.
