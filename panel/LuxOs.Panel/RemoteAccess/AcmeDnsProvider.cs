namespace LuxOs.Panel.RemoteAccess;

/// <summary>
/// A DNS provider of acme.sh, from the description its script carries in its <c>dns_&lt;name&gt;_info</c> variable: its
/// name, then the variables of its API under <c>Options:</c>, and another set under <c>OptionsAlt:</c> when it takes two
/// </summary>
/// <param name="Hook">The DNS hook of acme.sh, as <c>dns_cf</c></param>
/// <param name="Name">The name of the provider</param>
/// <param name="Variants">The sets of variables it takes, one of which is given</param>
public sealed record AcmeDnsProvider(string Hook, string Name, IReadOnlyList<IReadOnlyList<AcmeVariable>> Variants)
{
    #region Constants

    /// <summary>
    /// The line the listing of the host writes before the description of each script, followed by its hook
    /// </summary>
    public const string Marker = "### ";

    /// <summary>
    /// The command of the host that lists the descriptions of the DNS scripts of acme.sh, each after a marker line
    /// </summary>
    public const string ListingScript = """
        for script in /usr/share/acme.sh/dnsapi/dns_*.sh; do
          echo "### $(basename "$script" .sh)"
          sed -n "/^dns_[A-Za-z0-9_]*_info='/,/^'/p" "$script"
        done
        """;

    #endregion

    #region Public methods

    /// <summary>
    /// The providers of the output of <see cref="ListingScript"/>; a script without a description is left out
    /// </summary>
    /// <param name="listing">The output</param>
    /// <returns>The providers, in the order of their names</returns>
    public static IReadOnlyList<AcmeDnsProvider> Parse(string listing)
    {
        List<AcmeDnsProvider> providers = [];
        string? hook = null;
        List<string> lines = [];
        foreach (string line in listing.Split('\n').Append(Marker))
        {
            if (line.StartsWith(Marker, StringComparison.Ordinal))
            {
                if (hook is not null && Describe(hook, lines) is AcmeDnsProvider provider)
                    providers.Add(provider);
                hook = line[Marker.Length..].Trim();
                lines = [];
            }
            else
                lines.Add(line.TrimEnd('\r'));
        }
        return providers.OrderBy(provider => provider.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The provider a description tells, its name written as among the dynamic DNS providers when it is one of them
    /// </summary>
    /// <param name="hook">The hook of the script</param>
    /// <param name="lines">The lines of the description, from the line of the variable to the closing quote</param>
    /// <returns>The provider, none when the description holds no name</returns>
    private static AcmeDnsProvider? Describe(string hook, List<string> lines)
    {
        int start = lines.FindIndex(line => line.Contains("_info='", StringComparison.Ordinal));
        if (start < 0)
            return null;
        string name = lines[start][(lines[start].IndexOf("_info='", StringComparison.Ordinal) + "_info='".Length)..].Trim().TrimEnd('\'');
        if (name.Length == 0)
            return null;

        List<List<AcmeVariable>> variants = [];
        List<AcmeVariable>? current = null;
        foreach (string line in lines.Skip(start + 1))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith('\''))
                break;
            if (trimmed is "Options:" or "OptionsAlt:")
            {
                current = [];
                variants.Add(current);
            }
            else if (line.StartsWith(' ') && current is not null && trimmed.Length > 0)
            {
                string[] parts = trimmed.Split(' ', 2, StringSplitOptions.TrimEntries);
                string description = parts.Length > 1 ? parts[1] : string.Empty;
                current.Add(new AcmeVariable(parts[0], description, description.Contains("Optional", StringComparison.OrdinalIgnoreCase)));
            }
            else if (!line.StartsWith(' '))
                current = null;
        }
        name = DdnsProvider.All.FirstOrDefault(known => known.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name ?? name;
        return new AcmeDnsProvider(hook, name, variants.Where(variant => variant.Count > 0).Cast<IReadOnlyList<AcmeVariable>>().ToList());
    }

    #endregion
}

/// <summary>
/// A variable of the environment a DNS script of acme.sh reads
/// </summary>
/// <param name="Name">Its name, as <c>CF_Token</c></param>
/// <param name="Description">What it holds, as the script says</param>
/// <param name="Optional">Whether the script works without it</param>
public sealed record AcmeVariable(string Name, string Description, bool Optional);
