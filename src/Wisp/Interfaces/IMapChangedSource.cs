using System;

namespace Wisp.Interfaces
{
    // 0.12.25: the one piece of ICurrentMapService that HuntService needs, split out so the test project can
    // link HuntService without MonoGame (ICurrentMapService's other members use Xna types).
    public interface IMapChangedSource
    {
        event Action Changed;
    }
}
