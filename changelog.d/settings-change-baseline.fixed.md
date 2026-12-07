-   **A settings change starts over for components with nothing to compare too,** like one that only takes `ChildContent`
    or captured attributes. Their next render is reported as a first render, like any other component's. It could be
    called "avoidable" or "necessary" before.
