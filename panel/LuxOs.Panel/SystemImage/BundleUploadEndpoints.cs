using System.Globalization;

namespace LuxOs.Panel.SystemImage;

/// <summary>
/// The HTTP endpoints of the upload of a bundle, outside the connection of the pages: the page sends the file in pieces
/// at <see cref="Path"/>, each with the ticket it received when the upload began, which another site can neither read nor
/// send. A <c>GET</c> answers how many bytes arrived; a <c>POST</c> with the offset of its piece in
/// <see cref="OffsetHeader"/> appends it and answers the same, with 409 when the piece does not start where the bundle
/// ends, and 404 once the upload ended
/// </summary>
public static class BundleUploadEndpoints
{
    #region Constants

    /// <summary>
    /// The address of the endpoints
    /// </summary>
    public const string Path = "/system/bundle";

    /// <summary>
    /// The header of the ticket
    /// </summary>
    public const string TicketHeader = "X-Upload-Ticket";

    /// <summary>
    /// The header of the offset of a piece
    /// </summary>
    public const string OffsetHeader = "X-Upload-Offset";

    #endregion

    #region Public methods

    /// <summary>
    /// Adds the endpoints
    /// </summary>
    /// <param name="endpoints">The endpoints of the panel</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, (HttpRequest request, BundleUpload upload) =>
            upload.Received(request.Headers[TicketHeader]) is long received ? Results.Json(new Progress(received)) : Results.NotFound());

        endpoints.MapPost(Path, async (HttpRequest request, BundleUpload upload) =>
        {
            if (!long.TryParse(request.Headers[OffsetHeader], NumberStyles.None, CultureInfo.InvariantCulture, out long offset))
                return Results.BadRequest();

            (PieceOutcome outcome, long received) = await upload.AppendAsync(request.Headers[TicketHeader], offset, request.Body, request.HttpContext.RequestAborted);
            return outcome switch
            {
                PieceOutcome.Appended or PieceOutcome.Complete => Results.Json(new Progress(received)),
                PieceOutcome.Elsewhere => Results.Json(new Progress(received), statusCode: StatusCodes.Status409Conflict),
                PieceOutcome.TooLong => Results.StatusCode(StatusCodes.Status413PayloadTooLarge),
                PieceOutcome.Interrupted => Results.StatusCode(StatusCodes.Status400BadRequest),
                _ => Results.NotFound(),
            };
        });
    }

    #endregion

    #region Nested types

    /// <summary>
    /// The bytes of the bundle arrived so far
    /// </summary>
    /// <param name="Received">The bytes</param>
    private sealed record Progress(long Received);

    #endregion
}
