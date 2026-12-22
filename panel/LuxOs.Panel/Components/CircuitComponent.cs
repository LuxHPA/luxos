using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace LuxOs.Panel.Components;

/// <summary>
/// A component of the pages that draws in the culture of its browser whatever starts the drawing. It keeps the culture
/// it is created in, the one the request localization gave to the circuit, and its <see cref="InvokeAsync(Action)"/>
/// runs the work in that culture: the changes of the services, raised on threads of theirs or from the circuit of
/// another browser, draw the page again with its own strings, dates and numbers
/// </summary>
public abstract class CircuitComponent : ComponentBase
{
    #region Fields

    /// <summary>
    /// The culture of the formats of the browser
    /// </summary>
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    /// <summary>
    /// The culture of the strings of the browser
    /// </summary>
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

    #endregion

    #region Protected methods

    /// <summary>
    /// Runs the work on the thread of the renderer in the culture of the browser, then gives back the culture of the
    /// caller
    /// </summary>
    /// <param name="workItem">The work</param>
    /// <returns>The work, until it ends</returns>
    protected new Task InvokeAsync(Action workItem)
    {
        return base.InvokeAsync(() =>
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            CultureInfo uiCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentCulture = this._culture;
            CultureInfo.CurrentUICulture = this._uiCulture;
            try
            {
                workItem();
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = uiCulture;
            }
        });
    }

    /// <summary>
    /// Runs the work on the thread of the renderer in the culture of the browser, which lasts across its awaits and
    /// ends with it
    /// </summary>
    /// <param name="workItem">The work</param>
    /// <returns>The work, until it ends</returns>
    protected new Task InvokeAsync(Func<Task> workItem)
    {
        return base.InvokeAsync(async () =>
        {
            CultureInfo.CurrentCulture = this._culture;
            CultureInfo.CurrentUICulture = this._uiCulture;
            await workItem();
        });
    }

    #endregion
}
