using KurdiMart.Localization;
using KurdiMart.Player;
using UnityEngine;

namespace KurdiMart.World
{
    /// <summary>
    /// Entry point of the City scene: reads the menu choice (WorldSession) and places the player
    /// at their supermarket. Phase 1 is offline, so the player's store is always plot 1.
    /// </summary>
    public sealed class CitySceneController : MonoBehaviour
    {
        [SerializeField] WorldCatalog m_Worlds;
        [SerializeField] FirstPersonController m_Player;
        [SerializeField] SupermarketPlot[] m_Plots;

        public SupermarketPlot PlayerPlot { get; private set; }

        void Start()
        {
            PlayerPlot = FindPlayerPlot();
            if (PlayerPlot != null && PlayerPlot.SpawnPoint != null && m_Player != null)
            {
                var spawn = PlayerPlot.SpawnPoint;
                m_Player.Teleport(spawn.position, spawn.eulerAngles.y);
            }
        }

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
