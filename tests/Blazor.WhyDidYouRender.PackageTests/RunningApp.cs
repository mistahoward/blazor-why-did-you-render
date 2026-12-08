using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Blazor.WhyDidYouRender.PackageTests;

/// <summary>A built app, running on a free loopback port until it's disposed.</summary>
internal sealed class RunningApp : IAsyncDisposable
{
	private readonly CancellationTokenSource _deadline = new(TimeSpan.FromMinutes(1));
	private readonly HttpClient _http = new();
	private readonly StringBuilder _log = new();
	private readonly Process _process;

	public RunningApp(string project, string dll, string environment)
	{
		// Port 0 has the app pick a free port itself, so nothing else can take it first.
		var start = PackedLibraries.Dotnet(project, dll, "--urls", "http://127.0.0.1:0");
		start.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
		_process = new Process { StartInfo = start };
		_process.OutputDataReceived += (_, line) => AddToLog(line.Data);
		_process.ErrorDataReceived += (_, line) => AddToLog(line.Data);
		_process.Start();
		_process.BeginOutputReadLine();
		_process.BeginErrorReadLine();
	}

	/// <returns>The response's body.</returns>
	public async Task<string> AssertServesAsync(string path)
	{
		var address = (await WaitForLogAsync(@"Now listening on: (http://\S+)")).Groups[1].Value;
		try
		{
			using var response = await _http.GetAsync(address + path, _deadline.Token);
			Assert.True(
				response.StatusCode == HttpStatusCode.OK,
				$"{path} returned {response.StatusCode}. The app's log:\n{PackedLibraries.Tail(Log())}"
			);
			return await response.Content.ReadAsStringAsync(_deadline.Token);
		}
		catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
		{
			Assert.Fail($"{path} didn't respond: {exception.Message} The app's log:\n{PackedLibraries.Tail(Log())}");
			throw;
		}
	}

	/// <summary>Waits for a line, because the app writes its log from a background thread.</summary>
	public async Task<Match> WaitForLogAsync(string pattern)
	{
		while (true)
		{
			// Read before the log, so a line written just before either of them still counts.
			var isOver = _process.HasExited || _deadline.IsCancellationRequested;
			if (_process.HasExited)
				await _process.WaitForExitAsync(); // Also waits for the rest of its output.
			var match = Regex.Match(Log(), pattern);
			if (match.Success)
				return match;
			Assert.False(isOver, $"The app's log never matched `{pattern}`. The log:\n{PackedLibraries.Tail(Log())}");
			await Task.Delay(50);
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (!_process.HasExited)
			_process.Kill(entireProcessTree: true);
		await _process.WaitForExitAsync();
		_process.Dispose();
		_http.Dispose();
		_deadline.Dispose();
	}

	private void AddToLog(string? line)
	{
		lock (_log)
			_log.Append(line).Append('\n');
	}

	private string Log()
	{
		lock (_log)
			return _log.ToString();
	}
}
