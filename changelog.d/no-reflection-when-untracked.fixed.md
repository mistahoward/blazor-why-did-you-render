-   **Components that aren't tracked no longer cost any reflection.** With nothing registered, as in production when you
    only add WhyDidYouRender in development, the first component of each type still had its fields and parameters looked
    up, which allocated about 16 KB for a small one. Now that waits until a component is tracked.
-   **A component whose fields can't be read renders anyway.** One with a field from an assembly that wasn't deployed, say,
    used to throw as it was created. Now it renders untracked, and the failure is logged once (event id 1100).
