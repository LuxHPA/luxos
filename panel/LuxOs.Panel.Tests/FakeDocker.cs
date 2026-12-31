using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace LuxOs.Panel.Tests;

/// <summary>
/// A Docker Engine that keeps containers in memory and answers the requests the panel makes on them
/// </summary>
public sealed class FakeDocker : IDisposable
{
    #region Fields

    /// <summary>
    /// The server of the API
    /// </summary>
    private readonly WebApplication _server;

    /// <summary>
    /// The number of the last container created
    /// </summary>
    private int _created;

    #endregion

    #region Constructor

    /// <summary>
    /// Starts the engine on a free port of this computer
    /// </summary>
    public FakeDocker()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        this._server = builder.Build();
        this._server.Run(context => this.Answer(context.Request).ExecuteAsync(context));
        this._server.Start();
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public void Dispose() => ((IDisposable)this._server).Dispose();

    /// <summary>
    /// Adds a container
    /// </summary>
    /// <param name="name">Its name</param>
    /// <param name="status">Its state, as <c>running</c></param>
    /// <param name="service">The service it runs, for its label</param>
    /// <returns>The container</returns>
    public FakeContainer Add(string name, string status, string service = "")
    {
        FakeContainer container = new FakeContainer($"c{++this._created}", service) { Name = name, Status = status };
        lock (this.Containers)
            this.Containers.Add(container);
        return container;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Answers a request
    /// </summary>
    /// <param name="request">The request</param>
    /// <returns>The answer</returns>
    private IResult Answer(HttpRequest request)
    {
        // The path starts with the version of the API, when the client asks for one
        string[] path = request.Path.Value!.Split('/', StringSplitOptions.RemoveEmptyEntries).SkipWhile(part => part is not "containers" and not "images").ToArray();
        lock (this.Containers)
        {
            if (path is not ["containers", ..])
                return Results.Json(new JsonArray());
            if (path is [_, "json"])
                return Results.Json(new JsonArray(this.Containers.Where(container => container.Service.Length > 0).Select(container => (JsonNode)new JsonObject
                {
                    ["Id"] = container.Id,
                    ["State"] = container.Status,
                    ["Labels"] = new JsonObject { [Catalog.ContainerBlueprint.ServiceLabel] = container.Service },
                }).ToArray()));
            if (path is [_, "create"])
            {
                JsonNode parameters = JsonNode.ParseAsync(request.Body).GetAwaiter().GetResult()!;
                FakeContainer created = this.Add(request.Query["name"]!, "created", (string?)parameters["Labels"]?[Catalog.ContainerBlueprint.ServiceLabel] ?? string.Empty);
                created.Image = (string?)parameters["Image"] ?? string.Empty;
                created.Environment = parameters["Env"]?.AsArray().Select(variable => (string)variable!).ToList() ?? [];
                return Results.Json(new JsonObject { ["Id"] = created.Id }, statusCode: StatusCodes.Status201Created);
            }

            if (this.Containers.FirstOrDefault(container => container.Id == path[1] || container.Name == path[1]) is not FakeContainer target)
                return Results.Json(new JsonObject { ["message"] = "No such container" }, statusCode: StatusCodes.Status404NotFound);
            switch (path)
            {
                case [_, _, "json"]:
                    return Results.Json(new JsonObject { ["Id"] = target.Id, ["Name"] = "/" + target.Name, ["Image"] = "image", ["Config"] = new JsonObject { ["Image"] = target.Image, ["Env"] = new JsonArray(target.Environment.Select(variable => (JsonNode)variable).ToArray()) }, ["State"] = new JsonObject { ["Status"] = target.Status } });
                case [_, _, "start"] when this.Refuses(target):
                    return Results.Json(new JsonObject { ["message"] = "port is already allocated" }, statusCode: StatusCodes.Status500InternalServerError);
                case [_, _, "start"]:
                    target.Status = "running";
                    target.Started = DateTime.UtcNow;
                    break;
                case [_, _, "stop"]:
                    this.Stopped.Add(target.Name);
                    target.Status = target.Status == "created" ? "created" : "exited";
                    break;
                case [_, _, "rename"]:
                    target.Name = request.Query["name"]!;
                    break;
                default:
                    this.Containers.Remove(target);
                    break;
            }
            return Results.NoContent();
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// The address of the API
    /// </summary>
    public string Endpoint => this._server.Urls.Single();

    /// <summary>
    /// The containers
    /// </summary>
    public List<FakeContainer> Containers { get; } = [];

    /// <summary>
    /// The names of the containers stopped, in order
    /// </summary>
    public List<string> Stopped { get; } = [];

    /// <summary>
    /// The containers that do not start
    /// </summary>
    public Func<FakeContainer, bool> Refuses { get; set; } = _ => false;

    #endregion
}

/// <summary>
/// A container of the engine in memory
/// </summary>
/// <param name="id">Its id</param>
/// <param name="service">The service it runs</param>
public sealed class FakeContainer(string id, string service)
{
    #region Properties

    /// <summary>
    /// Its id
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    /// The service it runs
    /// </summary>
    public string Service { get; } = service;

    /// <summary>
    /// Its name
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Its state
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// When it started last
    /// </summary>
    public DateTime Started { get; set; }

    /// <summary>
    /// The image it was created from
    /// </summary>
    public string Image { get; set; } = string.Empty;

    /// <summary>
    /// The variables it was created with, as <c>NAME=value</c>
    /// </summary>
    public IList<string> Environment { get; set; } = [];

    #endregion
}
