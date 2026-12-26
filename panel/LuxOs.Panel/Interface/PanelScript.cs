using LuxHPA.Design.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace LuxOs.Panel.Interface;

/// <summary>
/// The functions of the page the panel uses besides those of the components, from its module <c>ui.js</c>
/// </summary>
public sealed class PanelScript : PageModule
{
    #region Constructor

    /// <summary>
    /// Creates the script of a circuit
    /// </summary>
    /// <param name="js">The JavaScript runtime of the page</param>
    public PanelScript(IJSRuntime js)
        : base(js, "./ui.js")
    {
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The time zone of the browser
    /// </summary>
    /// <returns>The zone, by its IANA name as <c>Europe/Rome</c></returns>
    public Task<string> TimeZoneAsync() => this.AskAsync<string>("timeZone");

    /// <summary>
    /// Starts the upload of the file chosen in a file input, in pieces over HTTP; the server reports its progress
    /// </summary>
    /// <param name="input">The file input</param>
    /// <param name="address">The address that receives the pieces</param>
    /// <param name="ticket">The ticket of the upload</param>
    /// <param name="owner">The object told, through its <c>UploadStopped</c> method with the ticket, when the upload gives up</param>
    /// <typeparam name="TOwner">The type of the owner</typeparam>
    /// <returns>A task that completes when the upload started</returns>
    public Task UploadFileAsync<TOwner>(ElementReference input, string address, string ticket, DotNetObjectReference<TOwner> owner)
        where TOwner : class =>
        this.RunAsync("uploadFile", input, address, ticket, owner);

    #endregion
}
