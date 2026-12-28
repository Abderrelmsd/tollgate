namespace Tollgate.Core.Accounts;

/// <summary>A paying customer. The Marten document id is the Passport tenant id.</summary>
public sealed class TenantAccount
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public string Email { get; set; } = "";

    public string PlanId { get; set; } = Plans.Free.Id;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The payment provider's customer reference, once one exists.</summary>
    public string? BillingCustomerRef { get; set; }

    /// <summary>A plan change waiting for the next period. Mid-month changes are out of scope (ADR-0006).</summary>
    public string? ScheduledPlanId { get; set; }

    /// <summary>The first period the scheduled plan applies to, as <c>yyyy-MM</c>.</summary>
    public string? ScheduledFrom { get; set; }

    /// <summary>The plan in force during <paramref name="period"/>.</summary>
    public Plan PlanFor(BillingPeriod period) =>
        ScheduledPlanId is not null && BillingPeriod.TryParse(ScheduledFrom, out var from) && period.CompareTo(from) >= 0
            ? Plans.Require(ScheduledPlanId)
            : Plans.Require(PlanId);

    /// <summary>Schedules <paramref name="planId"/> from the first day of the period after <paramref name="now"/>.</summary>
    public void ScheduleChange(string planId, DateTimeOffset now)
    {
        Plans.Require(planId);
        var next = BillingPeriod.Containing(now).Next;
        if (string.Equals(planId, PlanId, StringComparison.OrdinalIgnoreCase))
        {
            ScheduledPlanId = null;
            ScheduledFrom = null;
            return;
        }
        ScheduledPlanId = planId;
        ScheduledFrom = next.Id;
    }
}
