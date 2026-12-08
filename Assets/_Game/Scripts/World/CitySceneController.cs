using KurdiMart.Localization;
using UnityEngine;

namespace KurdiMart.World
{
    /// <summary>
    /// Entry point of the City scene: knows the plots and which one is the player's store.
    /// Players are spawned by the network PlayerSpawner at the store's spawn point.
    /// The store is built on the first plot; online, the HUD shows the plot claimed in the world directory.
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

        /// <summary>Localized "Erbil · Plot 3 · Online · code K7M2QX" text for the HUD.</summary>
        public string GetWorldInfoText()
        {
            var world = m_Worlds != null ? m_Worlds.Find(WorldSession.WorldId) : null;
            var worldName = world != null ? Loc.Get(world.NameKey) : WorldSession.WorldId.ToString();
            var mode = Net.GameSession.Mode;
            var online = mode == Net.SessionMode.OnlineHost || mode == Net.SessionMode.OnlineClient;
            // Online stores use the plot claimed in the world; on this device the store always stands on the first plot.
            var plotNumber = online || PlayerPlot == null ? WorldSession.PlotNumber : PlayerPlot.PlotNumber;
            string status;
            if (online)
                status = Loc.Format("hud.world_online", WorldSession.InviteCode);
            else if (mode == Net.SessionMode.LanHost || mode == Net.SessionMode.LanClient)
                status = Loc.Get("hud.world_lan");
            else
                status = Loc.Get("hud.world_offline");
            return Loc.Format("hud.world_info", worldName, plotNumber, status);
        }
    }
}
