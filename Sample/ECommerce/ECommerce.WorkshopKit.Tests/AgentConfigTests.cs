using Shouldly;
using Xunit;
using static ECommerce.WorkshopKit.Tests.AgentConfigs;

namespace ECommerce.WorkshopKit.Tests;

public class AgentConfigTests
{
    [Theory]
    [InlineData(Agent.ClaudeCode)]
    [InlineData(Agent.Codex)]
    [InlineData(Agent.OpenCode)]
    [InlineData(Agent.Antigravity)]
    public void EachClientsConfig_StartsTheAspireMcpServerWithoutItsResourceCommands(Agent agent)
    {
        CommandOf(agent, "aspire").ShouldBe("aspire agent mcp");
        Denies(agent, "aspire", "execute_resource_command").ShouldBeTrue();
    }
}
