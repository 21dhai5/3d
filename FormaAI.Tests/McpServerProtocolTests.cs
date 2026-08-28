using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FormaAI.Mcp;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace FormaAI.Tests;

public sealed class McpServerProtocolTests
{
    [Fact(Timeout = 60000)]
    public async Task ServerListsSkillToolsAndRoutesCallsThroughTheLiveScenePipe()
    {
        var repositoryRoot = FindRepositoryRoot();
        var serverProject = Path.Combine(repositoryRoot, "FormaAI.McpServer", "FormaAI.McpServer.csproj");
        Assert.True(File.Exists(serverProject), $"找不到 MCP Server 项目：{serverProject}");

        var pipeName = $"FormaAI.Tests.{Guid.NewGuid():N}";
        var sourceName = $"app-{Guid.NewGuid():N}";
        var pipeTask = RunFakeSceneHostAsync(pipeName);
        var environment = StdioClientTransportOptions.GetDefaultEnvironmentVariables();
        environment[FormaMcpProtocol.PipeEnvironmentVariable] = pipeName;
        environment[FormaMcpProtocol.SourceEnvironmentVariable] = sourceName;

        await using var client = await McpClient.CreateAsync(
            new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "forma-ai-test",
                Command = "dotnet",
                Arguments = ["run", "--project", serverProject, "--no-launch-profile"],
                WorkingDirectory = repositoryRoot,
                InheritEnvironmentVariables = false,
                EnvironmentVariables = environment,
            }));

        var tools = await client.ListToolsAsync();
        Assert.Contains(tools, tool => tool.Name == FormaMcpToolNames.ModelingBuildScene);
        Assert.Contains(tools, tool => tool.Name == FormaMcpToolNames.MaterialApply);
        Assert.Contains(tools, tool => tool.Name == FormaMcpToolNames.SceneGet);
        Assert.Contains(tools, tool => tool.Name == FormaMcpToolNames.ExportGlb);

        var result = await client.CallToolAsync(FormaMcpToolNames.SceneGet);
        var responseText = Assert.Single(result.Content.OfType<TextContentBlock>()).Text;
        Assert.Contains("协议测试场景", responseText);

        var request = await pipeTask;
        Assert.Equal(FormaMcpToolNames.SceneGet, request.Tool);
        Assert.Equal(sourceName, request.Source);
    }

    private static async Task<ScenePipeRequest> RunFakeSceneHostAsync(string pipeName)
    {
        await using var pipe = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.WaitForConnectionAsync();

        using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
        await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true,
        };
        var requestJson = await reader.ReadLineAsync();
        var request = JsonSerializer.Deserialize<ScenePipeRequest>(
            requestJson ?? throw new InvalidOperationException("测试 MCP 请求为空。"),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("测试 MCP 请求无效。");
        var response = new ScenePipeResponse
        {
            Id = request.Id,
            Success = true,
            Message = "{\"name\":\"协议测试场景\",\"parts\":[]}",
        };
        await writer.WriteLineAsync(JsonSerializer.Serialize(
            response,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        return request;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "FormaAI.Core", "FormaAI.Core.csproj")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("无法从测试输出定位仓库根目录。");
    }
}
