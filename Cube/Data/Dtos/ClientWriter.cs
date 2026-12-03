using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cube.Data.Dtos.Client;
using Cube.Data.Dtos.Types;

namespace Cube.Data.Dtos;

public sealed partial class ClientWriter(string @namespace, string generator, string baseName)
{
    static readonly HashSet<string> HelperMethods = ["BaseUrl", "SendAsync", "ReadAsync", "AddQuery", "QueryText", "AddCredentials", "PathValue", "Equals", "GetHashCode", "ToString", "GetType"];

    readonly RecordWriter types = new(@namespace, generator);

    public string ClientName => $"{baseName}Client";

    public string ConfigurationName => $"{baseName}Configuration";

    public IReadOnlyList<string> Write(DtoClient client, string directory)
    {
        Directory.CreateDirectory(directory);

        var configurationFile = Path.Combine(directory, $"{ConfigurationName}.cs");
        var clientFile = Path.Combine(directory, $"{ClientName}.cs");
        File.WriteAllText(configurationFile, RenderConfiguration(client));
        File.WriteAllText(clientFile, RenderClient(client));
        return [configurationFile, clientFile];
    }

    public string RenderConfiguration(DtoClient client)
    {
        var variables = VariablePropertiesOf(client);
        var credentials = CredentialPropertiesOf(client);

        // A URL holding variables is built by the client from their values: Url only overrides it
        var url = client.Url is null || variables.Count > 0 ? "null" : Literal(client.Url);
        var options = new List<(string Parameter, string Property, string Default)> { ("url", "Url", url) };
        options.AddRange(client.ServerVariables.Select(variable => (DtoNames.CamelCase(variables[variable.Name]), variables[variable.Name], variable.Default is null ? "null" : Literal(variable.Default))));
        options.AddRange(credentials.Values.Select(property => (DtoNames.CamelCase(property), property, "null")));

        var source = Header();
        source.AppendLine("using Cube.Env.Configuration;");
        source.AppendLine();
        source.AppendLine($"namespace {@namespace};");
        source.AppendLine();
        source.AppendLine($"public sealed class {ConfigurationName}(");
        source.AppendLine(string.Join(",\n", options.Select(option => $"    string? {DtoNames.Identifier(option.Parameter)} = {option.Default}")) + $") : ConfigurationElement<{ConfigurationName}>");
        source.AppendLine("{");
        source.AppendLine(string.Join("\n\n", options.Select(option => $"    public string? {option.Property} {{ get; }} = {DtoNames.Identifier(option.Parameter)};")));
        source.AppendLine("}");
        return source.ToString();
    }

    public string RenderClient(DtoClient client)
    {
        var authenticates = client.Authentications.Count > 0;
        var methods = new HashSet<string>(HelperMethods);
        var blocks = new List<string>
        {
            $"    readonly HttpClient http = handler is null ? new HttpClient() : new HttpClient(handler);",
            BaseUrlMethod(client),
        };
        blocks.AddRange(client.Operations.Select(operation => OperationMethod(operation, DtoNames.Unique($"{operation.Name}Async", methods, "Operation"), authenticates)));
        blocks.Add(SendMethod(authenticates));
        blocks.Add(ReadMethod());
        blocks.Add(QueryMethods());
        if (authenticates)
            blocks.Add(CredentialsMethod(client));
        blocks.Add(PathValueMethod());

        var source = Header();
        foreach (var import in new[] { "System", "System.Collections.Generic", "System.Globalization", "System.Linq", "System.Net.Http", "System.Net.Http.Json", "System.Text", "System.Text.Json", "System.Text.Json.Nodes", "System.Threading", "System.Threading.Tasks" })
            source.AppendLine($"using {import};");
        source.AppendLine();
        source.AppendLine($"namespace {@namespace};");
        source.AppendLine();
        source.AppendLine($"public sealed class {ClientName}({ConfigurationName} configuration, HttpMessageHandler? handler = null)");
        source.AppendLine("{");
        source.AppendLine(string.Join("\n\n", blocks));
        source.AppendLine("}");
        return source.ToString();
    }

    IReadOnlyDictionary<string, string> VariablePropertiesOf(DtoClient client)
    {
        var taken = new HashSet<string> { "Url" };
        return client.ServerVariables.ToDictionary(variable => variable.Name, variable => DtoNames.Unique(DtoNames.PascalCase(variable.Name), taken));
    }

    IReadOnlyDictionary<string, string> CredentialPropertiesOf(DtoClient client)
    {
        var taken = new HashSet<string>(VariablePropertiesOf(client).Values) { "Url" };
        return client.Authentications.Keys.ToDictionary(scheme => scheme, scheme => DtoNames.Unique(DtoNames.PascalCase(scheme), taken));
    }

    string BaseUrlMethod(DtoClient client)
    {
        if (client.ServerVariables.Count == 0)
        {
            return $$"""
                    public string BaseUrl() =>
                        configuration.Url ?? throw new InvalidOperationException("Cannot build the URL of the API: set Url in {{ConfigurationName}}");
                """;
        }

        var properties = VariablePropertiesOf(client);
        var checks = client.ServerVariables.Select(variable => $"        if (configuration.{properties[variable.Name]} is null)\n            missing.Add({Literal(properties[variable.Name])});");
        var replacements = client.ServerVariables.Select(variable => $".Replace({Literal($"{{{variable.Name}}}")}, configuration.{properties[variable.Name]})");

        return $$"""
                public string BaseUrl()
                {
                    if (configuration.Url is { } url)
                        return url;

                    var missing = new List<string>();
            {{string.Join("\n", checks)}}
                    if (missing.Count > 0)
                        throw new InvalidOperationException($"Cannot build the URL of the API: set [{string.Join("], [", missing)}] or Url in {{ConfigurationName}}");

                    return {{Literal(client.Url!)}}{{string.Concat(replacements)}};
                }
            """;
    }

    string OperationMethod(ClientOperation operation, string methodName, bool authenticates)
    {
        var taken = new HashSet<string> { "cancellationToken" };
        var pathNames = operation.PathParameters.ToDictionary(parameter => parameter.Placeholder, parameter => DtoNames.Unique(DtoNames.CamelCase(parameter.Placeholder), taken));
        var requestName = operation.Request is null ? null : DtoNames.Unique(RequestArgumentName(operation.Request), taken);
        var queryNames = operation.QueryParameters.ToDictionary(parameter => parameter.Key, parameter => DtoNames.Unique(DtoNames.CamelCase(parameter.Key), taken));

        // C# refuses an optional parameter before a required one
        var required = new List<string>();
        var optional = new List<string>();
        required.AddRange(operation.PathParameters.Select(parameter => $"{types.TypeOf(parameter.Type, "")} {DtoNames.Identifier(pathNames[parameter.Placeholder])}"));
        if (operation.Request is { } request && operation.RequestRequired)
            required.Add($"{types.TypeOf(request, "")} {DtoNames.Identifier(requestName!)}");
        if (operation.Request is { } optionalRequest && !operation.RequestRequired)
            optional.Add($"{types.TypeOf(optionalRequest, "")}? {DtoNames.Identifier(requestName!)} = null");
        foreach (var parameter in operation.QueryParameters)
        {
            var argument = $"{types.TypeOf(parameter.Type, "")}{(parameter.IsRequired ? "" : "?")} {DtoNames.Identifier(queryNames[parameter.Key])}";
            if (parameter.IsRequired)
                required.Add(argument);
            else
                optional.Add($"{argument} = null");
        }

        var arguments = string.Join(", ", [.. required, .. optional, "CancellationToken cancellationToken = default"]);
        var call = SendCallOf(operation, pathNames, requestName, queryNames, authenticates);

        if (operation.Response is not { } response)
            return $"    public Task<HttpResponseMessage> {methodName}({arguments}) =>\n        {call};";

        var responseType = $"{types.TypeOf(response, "")}?";
        return $$"""
                public async Task<{{responseType}}> {{methodName}}({{arguments}})
                {
                    using var response = await {{call}};
                    return await ReadAsync<{{responseType}}>(response, cancellationToken);
                }
            """;
    }

    string SendCallOf(ClientOperation operation, IReadOnlyDictionary<string, string> pathNames, string? requestName, IReadOnlyDictionary<string, string> queryNames, bool authenticates)
    {
        var request = requestName is null ? null : DtoNames.Identifier(requestName);
        var query = operation switch
        {
            { RequestInQuery: true } => $"JsonSerializer.SerializeToNode({request}) as JsonObject",
            { QueryParameters.Count: > 0 } => $"new JsonObject {{ {string.Join(", ", operation.QueryParameters.Select(parameter => $"[{Literal(parameter.Key)}] = JsonSerializer.SerializeToNode({DtoNames.Identifier(queryNames[parameter.Key])})"))} }}",
            _ => "null",
        };
        var body = request is null || operation.RequestInQuery ? "null" : request;
        var delimiters = operation.QueryDelimiters.Count == 0
            ? "null"
            : $"new Dictionary<string, string> {{ {string.Join(", ", operation.QueryDelimiters.Select(pair => $"[{Literal(pair.Key)}] = {Literal(pair.Value)}"))} }}";
        var schemes = $"[{string.Join(", ", operation.Security.Select(Literal))}]";

        List<string> arguments = [Literal(operation.Method), PathExpressionOf(operation, pathNames), query, body, delimiters];
        if (authenticates)
            arguments.Add(schemes);
        arguments.Add("cancellationToken");

        return $"SendAsync({string.Join(", ", arguments)})";
    }

    static string PathExpressionOf(ClientOperation operation, IReadOnlyDictionary<string, string> pathNames)
    {
        var parts = Placeholder().Split(operation.Path)
            .Select((part, index) => index % 2 == 0
                ? (part == "" ? null : Literal(part))
                : $"PathValue({DtoNames.Identifier(pathNames[part])})")
            .OfType<string>();

        return string.Join(" + ", parts);
    }

    static string RequestArgumentName(DtoType request) => request switch
    {
        ClassType => "request",
        ListType { Item: ClassType } => "items",
        _ => "body",
    };

    static string SendMethod(bool authenticates)
    {
        var schemesParameter = authenticates ? ", string[] schemes" : "";
        var credentials = authenticates ? "\n        AddCredentials(schemes, pairs, headers);" : "";

        return $$"""
                async Task<HttpResponseMessage> SendAsync(string method, string path, JsonObject? query, object? body, IReadOnlyDictionary<string, string>? delimiters{{schemesParameter}}, CancellationToken cancellationToken)
                {
                    var pairs = new List<string>();
                    var headers = new List<(string Name, string Value)>();
                    foreach (var (key, value) in query ?? new JsonObject())
                        AddQuery(pairs, key, value, delimiters?.GetValueOrDefault(key));{{credentials}}

                    var url = BaseUrl() + path + (pairs.Count > 0 ? "?" + string.Join("&", pairs) : "");
                    using var request = new HttpRequestMessage(new HttpMethod(method), url);
                    foreach (var (name, value) in headers)
                        request.Headers.TryAddWithoutValidation(name, value);
                    if (body is not null)
                        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

                    return await http.SendAsync(request, cancellationToken);
                }
            """;
    }

    static string ReadMethod() => """
            static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
            {
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"Could not read the response: the API answered {(int)response.StatusCode}", null, response.StatusCode);

                return await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            }
        """;

    // A list is one parameter per item unless the operation joins them, a map is written as key[name]=value
    static string QueryMethods() => """
            static void AddQuery(List<string> pairs, string key, JsonNode? value, string? delimiter)
            {
                switch (value)
                {
                    case null:
                        return;
                    case JsonArray items when delimiter is not null:
                        pairs.Add(Uri.EscapeDataString(key) + "=" + string.Join(delimiter == " " ? "%20" : delimiter, items.Select(item => Uri.EscapeDataString(QueryText(item)))));
                        return;
                    case JsonArray items:
                        foreach (var item in items)
                            AddQuery(pairs, key, item, null);
                        return;
                    case JsonObject entries:
                        foreach (var (name, entry) in entries)
                            AddQuery(pairs, $"{key}[{name}]", entry, null);
                        return;
                    default:
                        pairs.Add(Uri.EscapeDataString(key) + "=" + Uri.EscapeDataString(QueryText(value)));
                        return;
                }
            }

            static string QueryText(JsonNode? value) =>
                value is JsonValue text && text.GetValueKind() == JsonValueKind.String ? text.GetValue<string>() : value?.ToJsonString() ?? "";
        """;

    string CredentialsMethod(DtoClient client)
    {
        var properties = CredentialPropertiesOf(client);
        var statements = client.Authentications.Select(pair =>
        {
            var (scheme, authentication) = pair;
            var value = $"configuration.{properties[scheme]}";
            var assignment = authentication.Location switch
            {
                "query" => $"pairs.Add({Literal(Uri.EscapeDataString(authentication.Name) + "=")} + Uri.EscapeDataString({value}));",
                "cookie" => $"cookies.Add({Literal(authentication.Name + "=")} + {value});",
                _ => $"headers.Add(({Literal(authentication.Name)}, {(authentication.Prefix == "" ? value : $"{Literal(authentication.Prefix)} + {value}")}));",
            };

            return $"        if (schemes.Contains({Literal(scheme)}) && {value} is not null)\n            {assignment}";
        });

        // A request carries a single Cookie header, which every cookie scheme adds its cookie to
        var sendsCookies = client.Authentications.Values.Any(authentication => authentication.Location == "cookie");
        var cookies = sendsCookies ? "\n        var cookies = new List<string>();" : "";
        var cookieHeader = sendsCookies ? "\n\n        if (cookies.Count > 0)\n            headers.Add((\"Cookie\", string.Join(\"; \", cookies)));" : "";

        return $$"""
                void AddCredentials(string[] schemes, List<string> pairs, List<(string Name, string Value)> headers)
                {{{cookies}}
            {{string.Join("\n", statements)}}{{cookieHeader}}
                }
            """;
    }

    static string PathValueMethod() => """
            static string PathValue(object value) => Uri.EscapeDataString(value switch
            {
                bool flag => flag ? "true" : "false",
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? "",
            });
        """;

    StringBuilder Header()
    {
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated />");
        source.AppendLine($"// Generated by {generator}, regenerate it rather than editing it");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        return source;
    }

    static string Literal(string text) => JsonSerializer.Serialize(text);

    [GeneratedRegex(@"\{([^}]+)\}")]
    private static partial Regex Placeholder();
}
