namespace CODGuard.Services;

/// <summary>Optimistic concurrency helpers for the Order RowVersion.</summary>
internal static class Concurrency
{
    /// <summary>
    /// True when the RowVersion the user's page was built from differs from the one just loaded.
    /// Checked explicitly because EF only verifies RowVersion when it sends an UPDATE for the row,
    /// and some actions (e.g. adding an attempt) may not change any column of the order.
    /// </summary>
    public static bool IsStale(byte[] current, byte[] seenByUser) =>
        !current.AsSpan().SequenceEqual(seenByUser);
}
