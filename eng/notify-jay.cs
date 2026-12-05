#:property PublishAot=false

// Pushes one notice to Jay's phone through his ntfy server, for something that's waiting on him.
//
//   dotnet run eng/notify-jay.cs -- --from "<session name>" "<title>" "<what he needs to do>" [--link <url>] [--urgent]
//
// The title goes out as "[<session name>] <title>", so Jay knows which session to answer. The token is Jay's: he
// saves it in %USERPROFILE%\.config\ntfy\blazor-why-did-you-render-pc-token. Until that file exists, this skips the
// push and says so, without failing. It never prints the token, and refuses a notice that contains it.

using System.Net.Http.Headers;

const string Topic = "http://home:2586/wdyr-agents";

string? from = null, link = null;
var urgent = false;
var positional = new List<string>();
for (var i = 0; i < args.Length; i++)
{
	switch (args[i])
	{
		case "--from" when i + 1 < args.Length:
			from = args[++i];
			break;
		case "--link" when i + 1 < args.Length:
			link = args[++i];
			break;
		case "--urgent":
			urgent = true;
			break;
		default:
			positional.Add(args[i]);
			break;
	}
}

if (string.IsNullOrWhiteSpace(from) || positional.Count != 2)
{
	Console.Error.WriteLine("Usage: dotnet run eng/notify-jay.cs -- --from \"<session name>\" \"<title>\" \"<message>\" [--link <url>] [--urgent]");
	return 1;
}

var tokenPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "ntfy", "blazor-why-did-you-render-pc-token");
if (!File.Exists(tokenPath))
{
	Console.WriteLine($"Not pushed: there's no ntfy token at {tokenPath} yet. Jay creates it; tell him once and carry on.");
	return 0;
}

var token = File.ReadAllText(tokenPath).Trim();
var (title, message) = ($"[{from}] {positional[0]}", positional[1]);
var holdsToken = token.Length > 0 && $"{title}\n{message}\n{link}".Contains(token, StringComparison.Ordinal);
if (holdsToken)
{
	Console.Error.WriteLine("Refused: the notice contains the ntfy token.");
	return 1;
}

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
using var request = new HttpRequestMessage(HttpMethod.Post, Topic) { Content = new StringContent(message) };
request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
request.Headers.Add("Title", title);
request.Headers.Add("Priority", urgent ? "high" : "default");
if (link is not null)
	request.Headers.Add("Click", link);

try
{
	using var response = await http.SendAsync(request);
	if (!response.IsSuccessStatusCode)
	{
		Console.Error.WriteLine($"Not pushed: ntfy answered {(int)response.StatusCode} {response.ReasonPhrase}.");
		return 1;
	}
}
catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
{
	Console.Error.WriteLine($"Not pushed: couldn't reach ntfy at {Topic} ({exception.Message}).");
	return 1;
}

Console.WriteLine($"Pushed to Jay's phone: {title}");
return 0;
