using System.Security.Claims;

namespace Knowledge_MCP_Server.Infrastructure;

public sealed class UserContext(IHttpContextAccessor httpContextAccessor)
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    // Entra ID is using the 'oid' claimu (Object ID), the standard OIDC is using 'sub'
    public string? UserId =>
        User?.FindFirst("oid")?.Value ??
        User?.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
        User?.FindFirst("sub")?.Value;

    // The Group list form JWT token (the Group claims turning-on in Entra ID / IdP)
    public IReadOnlyList<string> GroupIds =>
        User?.FindAll("groups").Select(c => c.Value).ToList() ?? [];

    /// <summary>The OData filter for Azure AI Search.</summary>
    public string BuildSecurityFilter(bool onlyImages = false)
    {
        var conditions = new List<string>();

        if (onlyImages)
            conditions.Add("isImage eq true");

        if (string.IsNullOrWhiteSpace(UserId))
        {
            // If no logined user =  no access to documents, but the indexer can still run (it has its own identity).
            conditions.Add("ownerId eq '__unauthorized__'");
        }
        else if (GroupIds.Count > 0)
        {
            var groupsCsv = string.Join(",", GroupIds);
            conditions.Add($"(ownerId eq '{UserId}' or groupIds/any(g: search.in(g, '{groupsCsv}')))");
        }
        else
        {
            conditions.Add($"ownerId eq '{UserId}'");
        }

        return string.Join(" and ", conditions);
    }
}

