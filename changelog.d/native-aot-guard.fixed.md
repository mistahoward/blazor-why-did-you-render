-   **No more wrong "avoidable" under Native AOT.** An app compiled with it hides its fields from WhyDidYouRender, so a
    render that showed a change inside an object could be called avoidable. Tracking is off there now, whatever the
    settings say, and one warning says so (event id 1107). Trimmed apps and `dotnet run` are tracked as before.
