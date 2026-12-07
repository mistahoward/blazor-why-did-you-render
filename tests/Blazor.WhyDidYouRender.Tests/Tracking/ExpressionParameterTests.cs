using System.Linq.Expressions;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary><c>@bind-Value</c> passes a <c>ValueExpression</c>, which Razor builds afresh on every parent render.</summary>
public class ExpressionParameterTests
{
	[Theory]
	[InlineData("Ada", false)]
	[InlineData("Grace", true)]
	public void A_new_expression_cannot_be_compared_and_leaves_the_verdict_to_the_value(string next, bool isNecessary)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: false));
		using var _ = bunit;
		var name = "Ada";
		var cut = bunit.Render<BoundInput>(p => p.Add(c => c.Value, name).Add(c => c.ValueExpression, () => name));

		cut.Render(p => p.Add(c => c.Value, next).Add(c => c.ValueExpression, () => name));

		var render = tracking.LastFor<BoundInput>();
		Assert.Equal(isNecessary ? RenderVerdict.Necessary : RenderVerdict.Undetermined, render.Verdict);
		var expression = Assert.Single(render.Triggers.Parameters, p => p.Name == nameof(BoundInput.ValueExpression));
		Assert.Equal(ParameterChangeKind.CannotCompare, expression.Kind);
		Assert.Empty(render.StateChanges);
	}

	private sealed class BoundInput : TrackedComponentBase
	{
		[Parameter]
		public string? Value { get; set; }

		[Parameter]
		public Expression<Func<string>>? ValueExpression { get; set; }
	}
}
