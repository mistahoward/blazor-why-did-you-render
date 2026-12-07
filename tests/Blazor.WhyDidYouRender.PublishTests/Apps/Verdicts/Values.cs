using System.Text;

namespace Verdicts;

/// <summary>Something a component shows.</summary>
public interface IValue<T>
{
	string Text { get; }

	static abstract T Create();

	/// <summary>Changes it in place and returns it, or returns a new one.</summary>
	T Change();
}

public sealed record Immutable(string Text) : IValue<Immutable>
{
	public static Immutable Create() => new("a");

	public Immutable Change() => new(Text + "b");
}

public sealed class Mutable : IValue<Mutable>
{
	public string Text { get; private set; } = "a";

	public static Mutable Create() => new();

	public Mutable Change()
	{
		Text += "b";
		return this;
	}
}

/// <summary>The StringBuilder is there because .NET's own types are trimmed even when the app's aren't.</summary>
public sealed record HoldsMutable(StringBuilder Inner) : IValue<HoldsMutable>
{
	public string Text => Inner.ToString();

	public static HoldsMutable Create() => new(new StringBuilder("a"));

	public HoldsMutable Change()
	{
		Inner.Append('b');
		return this;
	}
}

/// <summary>Immutable but for a member nobody uses, which the trimmer removes.</summary>
public sealed class UnusedMember : IValue<UnusedMember>
{
	public string Text { get; } = "a";

	public string? Unused { get; set; }

	public static UnusedMember Create() => new();

	public UnusedMember Change() => this;
}
