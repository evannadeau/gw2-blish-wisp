using System;
using System.Collections.Generic;
using System.Text;

namespace Wisp.WikiData.Interfaces
{
    public interface IHasAdditionalImages
    {
        List<string> AdditionalImages { get; set; }
    }
}
