using UnityEngine;

namespace KurdiMart.World
{
    public enum PlotState
    {
        ForSale,
        PlayerStore,
        OtherPlayerStore
    }

    /// <summary>
    /// One of the supermarket plots on the city map (10 per world).
    /// Local frame: origin at the front edge (sidewalk side), +z points into the plot.
    /// </summary>
    public sealed class SupermarketPlot : MonoBehaviour
    {
        [SerializeField, Min(1)] int m_PlotNumber = 1;
        [SerializeField] PlotState m_State = PlotState.ForSale;
        [Tooltip("Where the owner spawns (inside the store, facing in).")]
        [SerializeField] Transform m_SpawnPoint;

        public int PlotNumber => m_PlotNumber;
        public PlotState State => m_State;
        public Transform SpawnPoint => m_SpawnPoint;
    }
}
