using System.Net.Http.Headers;
using LuxOs.Panel.Operations;

namespace LuxOs.Panel.Releases;

/// <summary>
/// The clients of the web the panel shares, named after the panel and its version
/// </summary>
public sealed class WebClients
{
    #region Constructor

    /// <summary>
    /// Creates the clients
    /// </summary>
    public WebClients()
    {
        ProductInfoHeaderValue product = new ProductInfoHeaderValue(typeof(WebClients).Assembly.GetName().Name!, ServiceBoard.PanelVersion);
        // The requests to the API are anonymous: the headers of this client are the ones every request to it carries,
        // the place of a token as well
        this.GitHub = new HttpClient { BaseAddress = new Uri("https://api.github.com/") };
        this.GitHub.DefaultRequestHeaders.UserAgent.Add(product);
        this.GitHub.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        this.Web = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        this.Web.DefaultRequestHeaders.UserAgent.Add(product);
    }

    #endregion

    #region Properties

    /// <summary>
    /// The client of the GitHub API
    /// </summary>
    public HttpClient GitHub { get; }

    /// <summary>
    /// The client of the registries and of the downloads
    /// </summary>
    public HttpClient Web { get; }

    #endregion
}
