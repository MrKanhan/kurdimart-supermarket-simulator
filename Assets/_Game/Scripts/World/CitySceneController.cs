using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.World
{
    /// <summary>
    /// Entry point of the City scene: knows the plots and which one is the player's store.
    /// Players are spawned by the network PlayerSpawner at the store's spawn point.
    /// Until the online world backend exists (Phase 5/6) the store is always plot 1.
    /// </summary>
    public sealed class CitySceneController : MonoBehaviour
    {
        [SerializeField] WorldCatalog m_Worlds;
        [SerializeField] SupermarketPlot[] m_Plots;

        public SupermarketPlot PlayerPlot { get; private set; }

        void Awake() => PlayerPlot = FindPlayerPlot();

        SupermarketPlot FindPlayerPlot()
        {
            if (m_Plots == null)
                return null;
            foreach (var plot in m_Plots)
            {
                if (plot != null && plot.State == PlotState.PlayerStore)
                    return plot;
            }
            return null;
        }

        /// <summary>Localized "Erbil · Plot 1 · Offline" text for the HUD.</summary>
        public string GetWorldInfoText()
        {
            var world = m_Worlds != null ? m_Worlds.Find(WorldSession.WorldId) : null;
            var worldName = world != null ? Loc.Get(world.NameKey) : WorldSession.WorldId.ToString();
            var plotNumber = PlayerPlot != null ? PlayerPlot.PlotNumber : WorldSession.PlotNumber;
            return Loc.Format("hud.world_info", worldName, plotNumber);
        }
    }
}
