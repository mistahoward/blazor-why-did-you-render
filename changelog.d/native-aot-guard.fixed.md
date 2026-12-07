-   **No more wrong "avoidable" under Native AOT.** An app published with it normally hides its fields from WhyDidYouRender, so a
    render that showed a change inside an object could be called avoidable. Tracking is off then, whatever the
    settings say, and one warning says so (event id 1107). Trimmed apps and `dotnet run` are tracked as before.
