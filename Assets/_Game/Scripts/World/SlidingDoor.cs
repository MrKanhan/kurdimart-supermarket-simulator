using UnityEngine;
using UnityEngine.AI;

namespace KurdiMart.World
{
    /// <summary>Automatic glass sliding door: opens when a player or an NPC is near it.</summary>
    public sealed class SlidingDoor : MonoBehaviour
    {
        [SerializeField] Transform m_LeftPanel;
        [SerializeField] Transform m_RightPanel;
        [SerializeField] float m_OpenDistance = 1.15f;
        [SerializeField] float m_Speed = 2.2f;
        [Tooltip("Size of the detection box around the door (local space).")]
        [SerializeField] Vector3 m_SensorSize = new Vector3(3.2f, 2.4f, 5f);

        readonly Collider[] m_Hits = new Collider[16];
        Vector3 m_LeftClosed;
        Vector3 m_RightClosed;
        float m_Open01;
        bool m_WantOpen;
        float m_NextCheck;

        void Awake()
        {
            if (m_LeftPanel != null)
                m_LeftClosed = m_LeftPanel.localPosition;
            if (m_RightPanel != null)
                m_RightClosed = m_RightPanel.localPosition;
        }

        void Update()
        {
            if (Time.time >= m_NextCheck)
            {
                m_NextCheck = Time.time + 0.15f;
                m_WantOpen = SomeoneNear();
            }

            m_Open01 = Mathf.MoveTowards(m_Open01, m_WantOpen ? 1f : 0f, Time.deltaTime * m_Speed);
            var offset = Mathf.SmoothStep(0f, 1f, m_Open01) * m_OpenDistance;
            if (m_LeftPanel != null)
                m_LeftPanel.localPosition = m_LeftClosed + Vector3.left * offset;
            if (m_RightPanel != null)
                m_RightPanel.localPosition = m_RightClosed + Vector3.right * offset;
        }

        bool SomeoneNear()
        {
            var center = transform.TransformPoint(new Vector3(0f, m_SensorSize.y * 0.5f, 0f));
            var count = Physics.OverlapBoxNonAlloc(center, m_SensorSize * 0.5f, m_Hits, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                if (m_Hits[i].GetComponentInParent<CharacterController>() != null || m_Hits[i].GetComponentInParent<NavMeshAgent>() != null)
                    return true;
            }
            return false;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(new Vector3(0f, m_SensorSize.y * 0.5f, 0f), m_SensorSize);
        }
    }
}
