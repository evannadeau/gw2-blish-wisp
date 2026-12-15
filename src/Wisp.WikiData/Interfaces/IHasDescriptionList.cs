using System.Collections.Generic;

namespace Wisp.WikiData.Interfaces
{
    public interface IHasDescriptionList
    {
        List<KeyValuePair<string, string>> DescriptionList { get; set; }
    }
}