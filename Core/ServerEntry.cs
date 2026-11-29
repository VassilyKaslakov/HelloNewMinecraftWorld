using System.Collections.Generic;

namespace Hnmw.Core;

public sealed class ServerEntry
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Display => string.IsNullOrWhiteSpace(Name) ? Address : $"{Name}  ·  {Address}";
}

public static class ServerListExtensions
{
    public static void AddOrUpdate(this List<ServerEntry> list, string name, string address)
    {
        var hit = list.Find(s => s.Address == address);
        if (hit != null) { hit.Name = name; return; }
        list.Add(new ServerEntry { Name = name, Address = address });
    }
}
