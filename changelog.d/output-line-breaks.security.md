-   **Text in a value can no longer forge a log line.** A field or parameter can hold text a visitor typed, and a line
    break in it used to start a new line in a plain text log, which could pass for a real entry. Line breaks, terminal
    escape codes, other control characters and characters that change the text direction now print as C#-style escapes
    such as `\n` and `\u001b`, in the log and the browser console. A quote inside a string prints as `\"`, and a
    backslash as `\\`, so a Windows path shows as `"C:\\temp"`.
