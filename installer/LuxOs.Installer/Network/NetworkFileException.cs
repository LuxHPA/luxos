namespace LuxOs.Installer.Network;

/// <summary>
/// A line of the network file is wrong; the message names the line and the mistake
/// </summary>
public sealed class NetworkFileException : Exception
{
    #region Constructor

    /// <summary>
    /// Creates the exception
    /// </summary>
    /// <param name="line">The number of the line, from 1</param>
    /// <param name="mistake">What is wrong</param>
    public NetworkFileException(int line, string mistake)
        : base($"network.txt, line {line}: {mistake}")
    {
        this.Line = line;
    }

    #endregion

    #region Properties

    /// <summary>
    /// The number of the wrong line, from 1
    /// </summary>
    public int Line { get; }

    #endregion
}
