namespace LuxOs.Installer.Disks;

/// <summary>
/// A disk Lux OS can be installed on
/// </summary>
/// <param name="Path">The device, as <c>/dev/sda</c></param>
/// <param name="Make">The maker, when the disk reports one apart from its model</param>
/// <param name="Model">The model</param>
/// <param name="Serial">The serial number</param>
/// <param name="Bytes">The size</param>
/// <param name="SectorBytes">The size of a logical sector</param>
/// <param name="Transport">The bus</param>
public sealed record Disk(string Path, string? Make, string? Model, string? Serial, long Bytes, int SectorBytes, DiskTransport Transport)
{
    /// <summary>
    /// The name of the disk for a person: make and model, or the device when the disk reports neither
    /// </summary>
    public string DisplayName => string.Join(' ', new[] { this.Make, this.Model }.OfType<string>()) is { Length: > 0 } name ? name : this.Path;
}
