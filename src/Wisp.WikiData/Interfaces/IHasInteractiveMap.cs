using Wisp.WikiData.Achievement;

namespace Wisp.WikiData.Interfaces
{
    public interface IHasInteractiveMap
    {
        InteractiveMapInformation InteractiveMap { get; set; }
    }
}