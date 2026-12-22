namespace LuxOs.Panel.Graphics;

/// <summary>
/// The graphics cards of the host
/// </summary>
public interface IGraphicsCards
{
    #region Methods

    /// <summary>
    /// Reads the cards that have a render node
    /// </summary>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The cards, by PCI address</returns>
    Task<IReadOnlyList<GraphicsCard>> CardsAsync(CancellationToken cancellation);

    /// <summary>
    /// The group that owns the render node of a card, which the container of LuxDSP joins
    /// </summary>
    /// <param name="card">The card</param>
    /// <param name="cancellation">Cancels the reading</param>
    /// <returns>The group id</returns>
    Task<int> RenderGroupAsync(GraphicsCard card, CancellationToken cancellation);

    #endregion
}
