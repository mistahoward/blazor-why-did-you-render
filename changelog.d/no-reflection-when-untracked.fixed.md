-   **Components that aren't tracked no longer have their fields and parameters looked up by reflection.** With nothing
    registered, as in production when you only add WhyDidYouRender in development, that still happened for the first
    component of each type, and allocated about 16 KB for a small one. Now it waits until a component is tracked.
-   **A component whose fields can't be read renders anyway.** One with a field from an assembly that wasn't deployed, say,
    used to throw as it was created. Now it renders untracked, and the failure is logged once (event id 1100).
