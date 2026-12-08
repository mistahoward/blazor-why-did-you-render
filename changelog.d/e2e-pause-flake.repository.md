-   The browser test that pauses and resumes a circuit waits for the first render's output before pausing. A JavaScript call
    still running when a circuit pauses makes Blazor throw an uncaught error, which failed the test now and then.
