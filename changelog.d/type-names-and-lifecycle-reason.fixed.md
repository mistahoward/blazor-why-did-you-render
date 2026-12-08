-   **Generic types print with the right arguments.** An array of them was ``List`1[]`` and is now `List<Person>[]`. A type
    nested in a generic one took that one's arguments, like `Row<Person>`, and is now `Grid<Person>.Row`. For a component
    like that, its name in the log, the browser console and the `whydidyourender.component` tag changes too.
-   **A click while a component loads no longer says it continues an async lifecycle method.** That
    "can't tell" now gives the reason "an async lifecycle method is running or has just finished".
