using KurdiMart.Audio;
using KurdiMart.Economy;
using KurdiMart.Inventory;
using KurdiMart.Localization;
using KurdiMart.Net;
using KurdiMart.Shelves;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// First-time tutorial: a small card at the top of the HUD that walks a new player through the
    /// core loop (order stock, carry and open a box, fill a shelf, set a price, open the store,
    /// serve a customer). Each step ends when the game state shows it was done. Shown once per
    /// device (it can be skipped, and turned on again from the pause menu by resetting the key).
    /// </summary>
    public sealed class TutorialGuide : MonoBehaviour
    {
        const string k_DoneKey = "km.tutorialDone";
        const float k_InfoStepSeconds = 9f;

        enum Step { Welcome, Order, Wait, PickUp, Open, Stock, Price, OpenStore, Serve, Done, Finished }

        Step m_Step = Step.Welcome;
        float m_StepTime;
        VisualElement m_Card;
        Label m_Title;
        Label m_Text;
        Label m_Progress;

        public static bool Done
        {
            get => PlayerPrefs.GetInt(k_DoneKey, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(k_DoneKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "City" && !Done)
                new GameObject("TutorialGuide").AddComponent<TutorialGuide>();
        }

        void Start()
        {
            var hud = FindFirstObjectByType<StoreHUD>();
            var document = hud != null ? hud.GetComponent<UIDocument>() : null;
            if (document == null || document.rootVisualElement == null)
            {
                Destroy(gameObject);
                return;
            }
            BuildCard(document.rootVisualElement);
            Loc.Subscribe(Refresh);
            SetStep(Step.Welcome);
        }

        void OnDestroy()
        {
            Loc.Unsubscribe(Refresh);
            m_Card?.RemoveFromHierarchy();
        }

        void BuildCard(VisualElement root)
        {
            m_Card = new VisualElement { name = "tutorialCard", pickingMode = PickingMode.Position };
            var s = m_Card.style;
            s.position = Position.Absolute;
            s.top = 74;
            s.left = new Length(50, LengthUnit.Percent);
            s.translate = new Translate(new Length(-50, LengthUnit.Percent), 0);
            s.width = 520;
            s.backgroundColor = new Color(1f, 1f, 1f, 0.96f);
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 14;
            s.borderLeftWidth = 6;
            s.borderLeftColor = new Color(0.12f, 0.55f, 0.31f);
            s.paddingTop = s.paddingBottom = 12;
            s.paddingLeft = s.paddingRight = 16;

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            m_Title = new Label();
            m_Title.style.fontSize = 18;
            m_Title.style.color = new Color(0.04f, 0.23f, 0.13f);
            m_Title.style.unityFontStyleAndWeight = FontStyle.Bold;
            m_Progress = new Label();
            m_Progress.style.fontSize = 14;
            m_Progress.style.color = new Color(0.4f, 0.45f, 0.42f);
            header.Add(m_Title);
            header.Add(m_Progress);

            m_Text = new Label();
            m_Text.style.fontSize = 16;
            m_Text.style.color = new Color(0.15f, 0.17f, 0.16f);
            m_Text.style.whiteSpace = WhiteSpace.Normal;
            m_Text.style.marginTop = 4;

            var skip = new Button(Skip) { text = Loc.Get("tutorial.skip"), name = "tutorialSkip" };
            skip.style.alignSelf = Align.FlexEnd;
            skip.style.marginTop = 6;
            skip.style.fontSize = 13;
            skip.style.backgroundColor = new Color(0.92f, 0.94f, 0.93f);
            skip.style.color = new Color(0.25f, 0.3f, 0.28f);

            m_Card.Add(header);
            m_Card.Add(m_Text);
            m_Card.Add(skip);
            root.Add(m_Card);
        }

        void Skip()
        {
            Done = true;
            Destroy(gameObject);
        }

        void SetStep(Step step)
        {
            m_Step = step;
            m_StepTime = Time.unscaledTime;
            if (step != Step.Welcome)
                GameAudio.Play(SoundId.TaskComplete, null, 0.6f);
            if (step == Step.Finished)
            {
                Done = true;
                Destroy(gameObject);
                return;
            }
            Refresh();
        }

        void Refresh()
        {
            if (m_Card == null)
                return;
            var key = m_Step.ToString().ToLowerInvariant();
            m_Title.text = Loc.Get("tutorial.title_" + key);
            m_Text.text = Loc.Get("tutorial." + key);
            var number = Mathf.Min((int)m_Step + 1, (int)Step.Done + 1);
            m_Progress.text = $"{number}/{(int)Step.Done + 1}";
            var skip = m_Card.Q<Button>("tutorialSkip");
            if (skip != null)
                skip.text = Loc.Get(m_Step == Step.Done ? "tutorial.close" : "tutorial.skip");
        }

        void Update()
        {
            var store = StoreState.Instance;
            var player = NetworkPlayer.Local;
            if (store == null || player == null)
                return;
            var elapsed = Time.unscaledTime - m_StepTime;
            var held = ProductBox.HeldBy(player.OwnerClientId);

            switch (m_Step)
            {
                case Step.Welcome:
                    if (elapsed > k_InfoStepSeconds)
                        SetStep(AnyBoxes() ? Step.PickUp : Step.Order);
                    break;
                case Step.Order:
                    if (store.Today.StockCost > 0 || AnyBoxes())
                        SetStep(AnyBoxes() ? Step.PickUp : Step.Wait);
                    break;
                case Step.Wait:
                    if (AnyBoxes())
                        SetStep(Step.PickUp);
                    break;
                case Step.PickUp:
                    if (held != null)
                        SetStep(held.IsOpen ? Step.Stock : Step.Open);
                    break;
                case Step.Open:
                    if (held != null && held.IsOpen)
                        SetStep(Step.Stock);
                    break;
                case Step.Stock:
                    if (AnyStock())
                        SetStep(Step.Price);
                    break;
                case Step.Price:
                    if (elapsed > k_InfoStepSeconds * 1.5f)
                        SetStep(store.IsOpen ? Step.Serve : Step.OpenStore);
                    break;
                case Step.OpenStore:
                    if (store.IsOpen)
                        SetStep(Step.Serve);
                    break;
                case Step.Serve:
                    if (store.Today.Customers > 0 || store.Today.Revenue > 0)
                        SetStep(Step.Done);
                    break;
                case Step.Done:
                    if (elapsed > k_InfoStepSeconds * 1.5f)
                        SetStep(Step.Finished);
                    break;
            }
        }

        static bool AnyBoxes()
        {
            foreach (var box in ProductBox.All)
            {
                if (box != null && !box.IsEmpty)
                    return true;
            }
            return false;
        }

        static bool AnyStock()
        {
            foreach (var shelf in ShelfSection.All)
            {
                if (shelf != null && shelf.Count > 0)
                    return true;
            }
            return false;
        }
    }
}
