using FareLang.Transfer;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Category("Simulation")]
public sealed class TransferTransactionSimulationTests
{
    [TestCase("stage", "stage rollback inspect", "synthetic interruption")]
    [TestCase("commit", "stage commit rollback inspect", "reconcile independently")]
    [TestCase("stage rollback", "stage rollback", "Outcome unknown")]
    [TestCase("commit rollback", "stage commit rollback", "Outcome unknown")]
    [TestCase("stage inspect", "stage rollback inspect", "could not be verified")]
    public void FailedCallbacksNeverTriggerAutomaticRetry(string failures, string expected, string reason)
    {
        // Arrange. These callbacks record control flow only.
        var calls = new List<string>();
        Task Step(string name)
        {
            calls.Add(name);
            return failures.Split(' ').Contains(name)
                ? Task.FromException(new TimeoutException("synthetic interruption"))
                : Task.CompletedTask;
        }

        // Act
        Task Run() => ImportTransaction.RunAsync(ImportMode.FixtureCommit, () => Step("stage"),
            () => Step("commit"), () => Step("rollback"), () => Step("inspect"));

        // Assert
        var error = Assert.CatchAsync<Exception>(Run);
        Assert.That(calls, Is.EqualTo(expected.Split(' ')));
        Assert.That(error!.Message, Does.Contain(reason));
        if (failures != "stage")
        {
            Assert.That(error, Is.TypeOf<TransferException>());
            Assert.That(error!.Message, Does.Contain("Do not replay the import"));
        }
    }
}
