namespace FareLang.Transfer;

// The callbacks are bound to one SqlTransaction by the importer. Keeping
// the decision logic separate lets offline fixtures simulate a failed commit
// or rollback without introducing failure switches into the production writer.
internal static class ImportTransaction
{
    public static async Task RunAsync(ImportMode mode, Func<Task> stage, Func<Task> commit,
        Func<Task> rollback, Func<Task> inspectAfterRollback)
    {
        var committing = false;
        try
        {
            await stage();
            if (mode is ImportMode.Commit or ImportMode.FixtureCommit)
            {
                committing = true;
                await commit();
                return;
            }
            if (mode != ImportMode.Rehearsal)
                throw new TransferException("Failure rehearsal did not reach its expected checkpoint.");
        }
        catch
        {
            await UndoAsync(rollback, inspectAfterRollback, committing);
            throw;
        }

        // Outside the catch so an unsuccessful rollback is never attempted twice.
        await UndoAsync(rollback, inspectAfterRollback, false);
    }

    private static async Task UndoAsync(Func<Task> rollback, Func<Task> inspect, bool committing)
    {
        try
        {
            await rollback();
        }
        catch
        {
            throw new TransferException(committing
                ? "Commit and rollback were not confirmed. Outcome unknown. Stop and inspect before retrying."
                : "Rollback was not confirmed. Outcome unknown. Stop and inspect before retrying.");
        }

        Console.WriteLine("Rollback acknowledged.");
        try
        {
            await inspect();
        }
        catch (TransferException) when (!committing)
        {
            // Preserve sanitized findings such as a changed identity counter.
            throw;
        }
        catch
        {
            throw new TransferException("Post-rollback state could not be verified. Stop and inspect before retrying.");
        }
        if (committing)
            throw new TransferException("Commit acknowledgement failed. Reconcile the target before retrying.");
    }
}
