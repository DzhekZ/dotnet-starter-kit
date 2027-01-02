using System.Security.Claims;
using FSH.Framework.Core.Common;
using FSH.Framework.Jobs;
using Hangfire;
using Hangfire.Client;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Framework.Tests.Jobs;

public sealed class FshJobFilterTests
{
    [Fact]
    public void Startup_job_can_be_created_without_request_parameters()
    {
        using ServiceProvider services = new ServiceCollection().AddHttpContextAccessor().BuildServiceProvider();
        var filter = new FshJobFilter(services);
        CreatingContext context = CreateContext();

        filter.OnCreating(context);
        context.Parameters.ShouldBeEmpty();
        filter.OnCreated(new CreatedContext(context, new BackgroundJob("1", context.Job, DateTime.UtcNow), false, null));
    }

    [Fact]
    public void Request_job_keeps_the_callers_user_id()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-42")], "test"))
        });
        using ServiceProvider services = new ServiceCollection().AddSingleton(accessor).BuildServiceProvider();
        var filter = new FshJobFilter(services);
        CreatingContext context = CreateContext();

        filter.OnCreating(context);

        context.Parameters[QueryStringKeys.UserId].ShouldBe("user-42");
    }

    private static CreatingContext CreateContext() => new(new CreateContext(
        Substitute.For<JobStorage>(),
        Substitute.For<IStorageConnection>(),
        Job.FromExpression(() => Console.WriteLine()),
        new EnqueuedState()));
}
