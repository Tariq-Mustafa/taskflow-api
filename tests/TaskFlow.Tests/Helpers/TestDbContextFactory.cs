using Microsoft.EntityFrameworkCore;
using TaskFlow.Api.Data;

namespace TaskFlow.Tests.Helpers;

public static class TestDbContextFactory
{
    public static TaskFlowDbContext Create(string? databaseName = null)
    {
        var options = new DbContextOptionsBuilder<TaskFlowDbContext>()
            .UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString())
            .Options;

        var context = new TaskFlowDbContext(options);
        context.Database.EnsureCreated();

        return context;
    }
}
