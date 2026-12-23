using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace LuxOs.Panel.Interface;

/// <summary>
/// The functions of the page that have no .NET API, from the module <c>ui.js</c> of this library
/// </summary>
public sealed class PageScript : IAsyncDisposable
{
    #region Fields

    /// <summary>
    /// The JavaScript runtime of the page
    /// </summary>
    private readonly IJSRuntime _js;

    /// <summary>
    /// The import of the module, started on first use
    /// </summary>
    private Task<IJSObjectReference>? _module;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the script of a circuit
    /// </summary>
    /// <param name="js">The JavaScript runtime of the page</param>
    public PageScript(IJSRuntime js)
    {
        this._js = js;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// The theme the browser keeps
    /// </summary>
    /// <returns><c>system</c>, <c>light</c> or <c>dark</c></returns>
    public async Task<string> ThemeModeAsync() => await (await this.ModuleAsync()).InvokeAsync<string>("themeMode");

    /// <summary>
    /// Keeps a theme in the browser and applies it
    /// </summary>
    /// <param name="mode"><c>system</c>, <c>light</c> or <c>dark</c></param>
    /// <returns>A task that completes when the theme is applied</returns>
    public async Task ChooseThemeAsync(string mode) => await (await this.ModuleAsync()).InvokeVoidAsync("chooseTheme", mode);

    /// <summary>
    /// The time zone of the browser
    /// </summary>
    /// <returns>The zone, by its IANA name as <c>Europe/Rome</c></returns>
    public async Task<string> TimeZoneAsync() => await (await this.ModuleAsync()).InvokeAsync<string>("timeZone");

    /// <summary>
    /// Opens a dialog as modal
    /// </summary>
    /// <param name="dialog">The dialog element</param>
    /// <returns>A task that completes when the dialog is open</returns>
    public async Task ShowDialogAsync(ElementReference dialog) => await (await this.ModuleAsync()).InvokeVoidAsync("showDialog", dialog);

    /// <summary>
    /// Closes a dialog, giving the focus back to what opened it
    /// </summary>
    /// <param name="dialog">The dialog element</param>
    /// <returns>A task that completes when the dialog is closed</returns>
    public async Task CloseDialogAsync(ElementReference dialog) => await (await this.ModuleAsync()).InvokeVoidAsync("closeDialog", dialog);

    /// <summary>
    /// Starts the upload of the file chosen in a file input, in pieces over HTTP; the server reports its progress
    /// </summary>
    /// <param name="input">The file input</param>
    /// <param name="address">The address that receives the pieces</param>
    /// <param name="ticket">The ticket of the upload</param>
    /// <param name="owner">The object told, through its <c>UploadStopped</c> method with the ticket, when the upload gives up</param>
    /// <typeparam name="TOwner">The type of the owner</typeparam>
    /// <returns>A task that completes when the upload started</returns>
    public async Task UploadFileAsync<TOwner>(ElementReference input, string address, string ticket, DotNetObjectReference<TOwner> owner)
        where TOwner : class =>
        await (await this.ModuleAsync()).InvokeVoidAsync("uploadFile", input, address, ticket, owner);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // An import still under way or failed has no reference to release
        if (this._module is null || !this._module.IsCompletedSuccessfully)
            return;

        try
        {
            await this._module.Result.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // A page that is gone took the reference with it
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The module, imported on first use
    /// </summary>
    /// <returns>The import of the module</returns>
    private Task<IJSObjectReference> ModuleAsync() => this._module ??= this._js.InvokeAsync<IJSObjectReference>("import", "./ui.js").AsTask();

    #endregion
}
