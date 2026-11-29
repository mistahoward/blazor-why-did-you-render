using System.Diagnostics.CodeAnalysis;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Logging;
using Blazor.WhyDidYouRender.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Moq;

namespace Blazor.WhyDidYouRender.Tests;

// These cover the v3 HttpContext session code, which is deleted at the v4 cutover (step 7 of the rebuild).
public class ServerSessionContextServiceTests
{
	private const string SessionIdKey = "WhyDidYouRender_SessionId";

	private readonly WhyDidYouRenderConfig _config = new() { Enabled = true };

	[Fact]
	public void GetSessionId_WhenHttpContextIsNull_ReturnsGuidBasedSessionId()
	{
		var service = CreateService(httpContext: null);

		var sessionId = service.GetSessionId();

		Assert.Matches(@"^server-[a-f0-9]{32}$", sessionId);
	}

	[Fact]
	public void GetSessionId_WhenSessionMiddlewareIsNotConfigured_ReturnsTraceIdentifierBasedSessionId()
	{
		// No ISessionFeature: HttpContext.Session throws here, which is what most apps look like.
		var httpContext = new DefaultHttpContext { TraceIdentifier = "test-trace-id-123" };
		var service = CreateService(httpContext);

		var sessionId = service.GetSessionId();

		Assert.Equal("server-test-trace-id-123", sessionId);
	}

	[Fact]
	public void GetSessionId_WhenResponseHasStarted_ReturnsTraceIdentifierWithoutTouchingTheSession()
	{
		var session = new FakeSession();
		var httpContext = CreateHttpContext(session, traceIdentifier: "test-trace-id-456", responseHasStarted: true);
		var service = CreateService(httpContext);

		var sessionId = service.GetSessionId();

		Assert.Equal("server-test-trace-id-456", sessionId);
		Assert.Equal(0, session.ReadCount);
		Assert.Equal(0, session.WriteCount);
	}

	[Fact]
	public void GetSessionId_WhenResponseHasStartedWithLogger_LogsDebugMessage()
	{
		var httpContext = CreateHttpContext(new FakeSession(), traceIdentifier: "test-trace-id-789", responseHasStarted: true);
		var logger = new Mock<IWhyDidYouRenderLogger>();
		var service = CreateService(httpContext, logger.Object);

		var sessionId = service.GetSessionId();

		Assert.Equal("server-test-trace-id-789", sessionId);
		logger.Verify(
			l => l.LogDebug(It.Is<string>(message => message.Contains("Response has started")), It.IsAny<Dictionary<string, object?>>()),
			Times.Once
		);
	}

	[Fact]
	public void GetSessionId_WhenSessionAccessThrows_ReturnsTraceIdentifierFallback()
	{
		var session = new FakeSession { ThrowOnAccess = new InvalidOperationException("Session cannot be established") };
		var httpContext = CreateHttpContext(session, traceIdentifier: "test-trace-id-error");
		var service = CreateService(httpContext);

		var sessionId = service.GetSessionId();

		Assert.Equal("server-test-trace-id-error", sessionId);
	}

	[Fact]
	public void GetSessionId_WhenSessionAccessThrowsWithLogger_LogsError()
	{
		var failure = new InvalidOperationException("Session cannot be established");
		var httpContext = CreateHttpContext(new FakeSession { ThrowOnAccess = failure }, traceIdentifier: "test-trace-id-error-log");
		var logger = new Mock<IWhyDidYouRenderLogger>();
		var service = CreateService(httpContext, logger.Object);

		var sessionId = service.GetSessionId();

		Assert.Equal("server-test-trace-id-error-log", sessionId);
		logger.Verify(
			l =>
				l.LogError(
					It.Is<string>(message => message.Contains("Failed to access session")),
					failure,
					It.IsAny<Dictionary<string, object?>>()
				),
			Times.Once
		);
	}

	[Fact]
	public void GetSessionId_WhenSessionHasAnId_ReturnsIt()
	{
		var session = new FakeSession();
		session.SetString(SessionIdKey, "server-existing-session-12345");
		var service = CreateService(CreateHttpContext(session));

		var sessionId = service.GetSessionId();

		Assert.Equal("server-existing-session-12345", sessionId);
		Assert.Equal(1, session.WriteCount); // only the arrange step wrote
	}

	[Fact]
	public void GetSessionId_WhenSessionHasNoId_CreatesAndStoresOne()
	{
		var session = new FakeSession();
		var service = CreateService(CreateHttpContext(session));

		var sessionId = service.GetSessionId();

		Assert.Matches(@"^server-[a-f0-9]{32}$", sessionId);
		Assert.Equal(sessionId, session.GetString(SessionIdKey));
	}

	[Fact]
	public void GetSessionId_WhenCalledMultipleTimes_ReturnsTheSameIdAndStoresItOnce()
	{
		var session = new FakeSession();
		var service = CreateService(CreateHttpContext(session));

		var first = service.GetSessionId();
		var second = service.GetSessionId();
		var third = service.GetSessionId();

		Assert.Equal(first, second);
		Assert.Equal(second, third);
		Assert.Equal(1, session.WriteCount);
	}

	[Fact]
	public async Task SessionInfo_WhenSessionMiddlewareIsNotConfigured_DoesNothingAndDoesNotThrow()
	{
		var service = CreateService(new DefaultHttpContext());

		await service.SetSessionInfoAsync("key", "value");
		var value = await service.GetSessionInfoAsync<string>("key");
		await service.RemoveSessionInfoAsync("key");
		await service.ClearSessionAsync();

		Assert.Null(value);
	}

	[Fact]
	public void StorageDescription_ReturnsCorrectDescription()
	{
		var service = CreateService(httpContext: null);

		Assert.Equal("Server-side session storage (HttpContext.Session)", service.StorageDescription);
	}

	[Fact]
	public void SupportsPersistentStorage_ReturnsTrue()
	{
		var service = CreateService(httpContext: null);

		Assert.True(service.SupportsPersistentStorage);
	}

	[Fact]
	public void SupportsCrossRequestPersistence_ReturnsTrue()
	{
		var service = CreateService(httpContext: null);

		Assert.True(service.SupportsCrossRequestPersistence);
	}

	private ServerSessionContextService CreateService(HttpContext? httpContext, IWhyDidYouRenderLogger? logger = null)
	{
		var accessor = new HttpContextAccessor { HttpContext = httpContext };
		return new ServerSessionContextService(accessor, _config, logger);
	}

	private static DefaultHttpContext CreateHttpContext(ISession session, string traceIdentifier = "trace", bool responseHasStarted = false)
	{
		var httpContext = new DefaultHttpContext { TraceIdentifier = traceIdentifier };
		httpContext.Features.Set<ISessionFeature>(new TestSessionFeature { Session = session });
		if (responseHasStarted)
			httpContext.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
		return httpContext;
	}

	private sealed class TestSessionFeature : ISessionFeature
	{
		public required ISession Session { get; set; }
	}

	private sealed class StartedResponseFeature : HttpResponseFeature
	{
		public override bool HasStarted => true;
	}

	/// <summary>
	/// In-memory <see cref="ISession"/>. <c>GetString</c>/<c>SetString</c> are extension methods over
	/// <see cref="TryGetValue"/> and <see cref="Set"/>, so a Moq setup on them can't work.
	/// </summary>
	private sealed class FakeSession : ISession
	{
		private readonly Dictionary<string, byte[]> _values = [];

		public Exception? ThrowOnAccess { get; init; }

		public int ReadCount { get; private set; }

		public int WriteCount { get; private set; }

		public bool IsAvailable => true;

		public string Id { get; } = Guid.NewGuid().ToString("N");

		public IEnumerable<string> Keys => _values.Keys;

		public void Clear() => _values.Clear();

		public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

		public void Remove(string key) => _values.Remove(key);

		public void Set(string key, byte[] value)
		{
			ThrowIfConfigured();
			WriteCount++;
			_values[key] = value;
		}

		public bool TryGetValue(string key, [NotNullWhen(true)] out byte[]? value)
		{
			ThrowIfConfigured();
			ReadCount++;
			return _values.TryGetValue(key, out value);
		}

		private void ThrowIfConfigured()
		{
			if (ThrowOnAccess is not null)
				throw ThrowOnAccess;
		}
	}
}
