using System.Globalization;
using FluentAssertions;
using Recordum.Core.Errors;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Xunit;

namespace Recordum.Presentation.Tests.Bootstrap;

public class StartupFailureTests
{
    [Fact]
    public void Each_failure_of_an_update_says_what_the_user_can_do()
    {
        StartupFailure.Describe(new DatabaseUpdateException("log", noSpace: true, bytesNeeded: 3 * 1048576))
            .Should().Be(string.Format(CultureInfo.CurrentCulture, Strings.Startup_Update_NoSpace, $"{3.0:F1}\u00A0MB"));
        StartupFailure.Describe(new DatabaseUpdateException("log", noSpace: true, inner: new IOException("disk full")))
            .Should().Be(Strings.Startup_Update_DiskFull);
        StartupFailure.Describe(new DatabaseUpdateException("log", inner: new IOException("in use")))
            .Should().Be(Strings.Startup_Update_Failed);
        StartupFailure.Describe(new DatabaseUpdateException("log", isNewer: true)).Should().Be(Strings.Startup_Update_DataIsNewer);
        StartupFailure.Describe(new DatabaseUpdateException("log", isTrial: true)).Should().Be(Strings.Startup_Update_DataIsTrial);
        StartupFailure.Describe(new InvalidOperationException("altro")).Should().Contain("altro");
    }
}
