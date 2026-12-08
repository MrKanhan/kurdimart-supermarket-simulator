using KurdiMart.Audio;
using UnityEngine;

namespace KurdiMart.Player
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonController : MonoBehaviour
    {
        [SerializeField] PlayerInputReader m_Input;
        [SerializeField] Transform m_CameraRoot;
        [SerializeField] float m_WalkSpeed = 3.4f;
        [SerializeField] float m_RunSpeed = 6f;
        [SerializeField] float m_Acceleration = 16f;
        [SerializeField] float m_Gravity = -20f;
        [SerializeField] float m_MinPitch = -80f;
        [SerializeField] float m_MaxPitch = 80f;

        CharacterController m_Controller;
        Vector3 m_PlanarVelocity;
        float m_VerticalSpeed;
        float m_Pitch;

        public Transform CameraRoot => m_CameraRoot;

        void Awake()
        {
            m_Controller = GetComponent<CharacterController>();
            if (m_Input == null)
                m_Input = GetComponent<PlayerInputReader>();
        }

        void Update()
        {
            var deltaTime = Time.deltaTime;
            var active = m_Input.GameplayEnabled;

            // Always read look so touch drags made while a menu is open do not pile up.
            var look = m_Input.ReadLookDegrees(deltaTime);
            if (active)
            {
                transform.Rotate(0f, look.x, 0f, Space.World);
                m_Pitch = Mathf.Clamp(m_Pitch - look.y, m_MinPitch, m_MaxPitch);
                m_CameraRoot.localRotation = Quaternion.Euler(m_Pitch, 0f, 0f);
            }

            var move = active ? m_Input.Move : Vector2.zero;
            var speed = active && m_Input.Sprint ? m_RunSpeed : m_WalkSpeed;
            var target = (transform.right * move.x + transform.forward * move.y) * speed;
            m_PlanarVelocity = Vector3.MoveTowards(m_PlanarVelocity, target, m_Acceleration * deltaTime);

            if (m_Controller.isGrounded && m_VerticalSpeed < 0f)
                m_VerticalSpeed = -2f;
            m_VerticalSpeed += m_Gravity * deltaTime;

            m_Controller.Move((m_PlanarVelocity + Vector3.up * m_VerticalSpeed) * deltaTime);

            // Footsteps: one every 0.7 m walked on the ground (a bit further apart when running).
            if (m_Controller.isGrounded)
            {
                m_StepDistance += m_PlanarVelocity.magnitude * deltaTime;
                var stride = m_PlanarVelocity.magnitude > m_WalkSpeed * 1.2f ? 0.95f : 0.7f;
                if (m_StepDistance >= stride)
                {
                    m_StepDistance = 0f;
                    GameAudio.Play(SoundId.Footstep, null, 0.8f);
                }
            }
        }

        float m_StepDistance;

        /// <summary>Moves the player without the CharacterController fighting the change.</summary>
        public void Teleport(Vector3 position, float yaw)
        {
            m_Controller.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            m_Controller.enabled = true;
            m_PlanarVelocity = Vector3.zero;
            m_VerticalSpeed = 0f;
        }
    }
}
