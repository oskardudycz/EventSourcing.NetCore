using System.Text.Json.Nodes;

namespace ECommerce.Tests.Documents;

public static class JvmDocuments
{
    public static JsonNode Read(string fileName) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "eventcatalog", "specs", fileName)))!;
}
