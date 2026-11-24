using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Main menu logic for the EmptyScene start UI (OperationStartEmpty prefab).
///
/// Main page: "Nursing · Level-1", "Surgical · Level-2" and "Robotic · Level-3" (STEVE, a separate app) open their pages.
/// Level pages: one card per procedure in <see cref="level1"/> / <see cref="level2"/>, cloned at runtime from
/// the main-page card so they share the MAGES look, hand-ray interaction and button animation; plus a Back button.
/// To add a procedure: add its scene to Build Settings and an entry to the list on this component.
/// </summary>
public class MainMenuScript : MonoBehaviour
{
    [Serializable]
    public struct ProcedureEntry
    {
        public string title;
        public string subtitle;
        public string scene;

        public ProcedureEntry(string title, string subtitle, string scene)
        {
            this.title = title;
            this.subtitle = subtitle;
            this.scene = scene;
        }
    }

    [Header("Level 1 · Nursing")]
    [SerializeField] private string level1Heading = "Level 1 · Nursing Procedures";
    [SerializeField] private List<ProcedureEntry> level1 = new List<ProcedureEntry>
    {
        new ProcedureEntry("Vaccination", "Deltoid vaccine", "MAGESVaccineScene"),
        new ProcedureEntry("Vital Signs", "SpO2 · BP · Temp", "VitalSigns"),
        new ProcedureEntry("IM Injection", "Vial to deltoid", "IMInjection"),
        new ProcedureEntry("Wound Dressing", "Aseptic change", "WoundDressing"),
        new ProcedureEntry("IV Cannulation", "Peripheral line", "IVCannulation"),
        new ProcedureEntry("IV Drip Change", "New saline bag", "IVDripChange"),
    };

    [Header("Level 2 · Minor surgery")]
    [SerializeField] private string level2Heading = "Level 2 · Minor Surgical Procedures";
    [SerializeField] private List<ProcedureEntry> level2 = new List<ProcedureEntry>
    {
        // In order of difficulty: clinic procedures first, then the operating theatre.
        new ProcedureEntry("Laceration Repair", "Clinic · Sutures", "LacerationRepair"),
        new ProcedureEntry("Abscess I&D", "Clinic · Drain & pack", "AbscessDrainage"),
        new ProcedureEntry("Lesion Excision", "Clinic · Forearm", "LesionExcision"),
        new ProcedureEntry("Cyst Excision", "Theatre · Neck", "CystExcision"),
        new ProcedureEntry("Node Biopsy", "Theatre · Neck", "NodeBiopsy"),
        new ProcedureEntry("Neuromonitoring", "Theatre · Nerve checks", "Neuromonitoring"),
    };

    [Header("Level 3 · Robotic surgery (STEVE, separate app)")]
    [SerializeField] private string level3Heading = "Level 3 · Robotic Surgery";
    [SerializeField] private List<ProcedureEntry> level3 = new List<ProcedureEntry>
    {
        // scene "RoboticSurgery@<STEVE task scene>": the MAGES hand-off scene, then the STEVE task it opens.
        // Row 1: two skills drills, then suturing. Row 2: three robotic operations (2026-11-20: fewer drills,
        // more real procedures). One-arm path, wrist dexterity and visual abstraction overlap these and were dropped.
        new ProcedureEntry("Two-Arm Control", "Training · Both arms", "RoboticSurgery@Training1_LR"),
        new ProcedureEntry("Peg Transfer", "Training · Steady hand", "RoboticSurgery@Training3"),
        new ProcedureEntry("Robotic Suturing", "Procedure · Wound closure", "RoboticSurgery@Suturing"),
        new ProcedureEntry("Thymectomy", "Procedure · Chest", "RoboticSurgery@Thymectomy"),
        new ProcedureEntry("Nephrectomy", "Procedure · Kidney", "RoboticSurgery@Nephrectomy"),
        new ProcedureEntry("Liver Resection", "Procedure · Liver", "RoboticSurgery@LiverResection"),
    };

    // Card layout in menu (root) space, metres: icon-centre columns / rows inside the dark container.
    private static readonly float[] Columns = { -0.72f, -0.20f, 0.32f };
    private static readonly float[] Rows = { 0.03f, -0.17f };
    private const float ContainerTop = 0.12f, ContainerBottom = -0.26f, ContainerWidth = 1.62f;

    private Transform content;
    private GameObject levelCardTemplate, levelTwoCard, levelThreeCard, avatarButton, quitButton;
    private RectTransform container;
    private TMP_Text heading;
    private string mainHeading;
    private Vector2 containerSize;
    private Vector3 containerPos;
    private readonly List<GameObject> levelOneItems = new List<GameObject>();
    private readonly List<GameObject> levelTwoItems = new List<GameObject>();
    private readonly List<GameObject> levelThreeItems = new List<GameObject>();
    private GameObject backButton;
    private bool built;

    [Header("Hand input toggle")]
    [SerializeField] private Color glovesColor = new Color(0.20f, 0.70f, 0.35f);
    [SerializeField] private Color controllersColor = new Color(0.90f, 0.55f, 0.15f);

    private TMP_Text inputToggleText;
    private Graphic inputToggleDot;

    // Fallback when the gloves are off: Gloves mode suppresses controller input in MAGES, so the toggle
    // button can't be pressed. Holding A or X for a second switches mode (read straight from the XR device).
    private const float HoldToToggleSeconds = 1f;
    private float primaryHeld;
    private static readonly List<UnityEngine.XR.InputDevice> xrDevices = new List<UnityEngine.XR.InputDevice>();

    private void Start()
    {
        BuildInputToggle();
        SetupLevelTwoCard();
        SetupLevelThreeCard();
    }

    private void Update()
    {
        bool pressed = false;
        UnityEngine.XR.InputDevices.GetDevicesWithCharacteristics(UnityEngine.XR.InputDeviceCharacteristics.Controller, xrDevices);
        for (int i = 0; i < xrDevices.Count; i++)
        {
            if (xrDevices[i].TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool b) && b) { pressed = true; break; }
        }

        primaryHeld = pressed ? primaryHeld + Time.unscaledDeltaTime : 0f;
        if (primaryHeld >= HoldToToggleSeconds)
        {
            primaryHeld = float.NegativeInfinity; // once per hold; the scene reloads anyway
            ToggleHandInput();
        }
    }

    // ------------------------------------------------------------------ button targets (Inspector)

    /// <summary>Switches Gloves / Controllers and reloads the menu so the choice takes effect.</summary>
    public void ToggleHandInput()
    {
        var mode = OramaVR.RokokoMAGES.RokokoInputMode.Toggle();
        Debug.Log("ROKOKO_MAGES | MainMenuScript: hand input set to " + mode);
        RefreshInputToggle();
        Load(SceneManager.GetActiveScene().name);
    }

    public void OpenLevel1()
    {
        if (!BuildLevels()) return;
        ShowPage(1);
    }

    public void OpenLevel2()
    {
        if (!BuildLevels()) return;
        ShowPage(2);
    }

    public void OpenLevel3()
    {
        if (!BuildLevels()) return;
        ShowPage(3);
    }

    public void BackToMain() => ShowPage(0);

    public void VaccineScene() => Load("MAGESVaccineScene");

    public void Neuromonitoring() => Load("Neuromonitoring");

    // Alias for legacy typo binding in Inspector ("Neuromonitoing")
    public void Neuromonitoing() => Neuromonitoring();

    public void MainMenuScene()
    {
        // The main menu is the EmptyScene (there is no "MainMenu" scene in Build Settings).
        Load("EmptyScene");
    }

    public void ExitGame()
    {
        Debug.Log("ROKOKO_MAGES | MainMenuScript: Exiting Game...");
        Application.Quit();
    }

    // ------------------------------------------------------------------ internals

    private static void Load(string scene)
    {
        // Level 3 cards: "RoboticSurgery@Training1" = MAGES hand-off scene + the STEVE task it opens.
        int at = scene.IndexOf('@');
        if (at > 0)
        {
            OramaVR.SteveLink.SteveLink.SelectedTask = scene.Substring(at + 1);
            scene = scene.Substring(0, at);
        }

        Debug.Log("ROKOKO_MAGES | MainMenuScript: Loading scene " + scene + "...");
        SceneManager.LoadScene(scene);
    }

    private bool BuildLevels()
    {
        if (built) return true;

        content = transform.Find("InterfaceContent");
        if (content == null)
        {
            Debug.LogWarning("MainMenuScript: InterfaceContent not found; level pages need the OperationStartEmpty layout.");
            return false;
        }

        levelCardTemplate = Child("OPStartButton");
        levelTwoCard = Child("NetworkingButton");
        avatarButton = Child("CharacterCustomizationButton");
        quitButton = Child("QuitButton");
        var headingGo = Child("WelcomeText");
        var containerGo = Child("Background/ButtonContainer");
        if (levelCardTemplate == null || quitButton == null) return false;

        heading = headingGo != null ? headingGo.GetComponent<TMP_Text>() : null;
        mainHeading = heading != null ? heading.text : string.Empty;
        container = containerGo != null ? containerGo.GetComponent<RectTransform>() : null;
        if (container != null)
        {
            containerSize = container.sizeDelta;
            containerPos = container.localPosition;
        }

        AddCards(level1, levelOneItems);
        AddCards(level2, levelTwoItems);
        AddCards(level3, levelThreeItems);

        // Back button: a copy of "Exit App", placed where "Edit Avatar" is (avatar is hidden on level pages).
        backButton = Instantiate(quitButton, content);
        backButton.name = "BackButton";
        if (avatarButton != null)
        {
            backButton.transform.localPosition = quitButton.transform.localPosition +
                (IconCentre(avatarButton.transform) - IconCentre(quitButton.transform));
        }

        SetText(backButton.transform, "ButtonText", "Back");
        Rebind(backButton, BackToMain);
        backButton.SetActive(false);

        built = true;
        return true;
    }

    private void AddCards(List<ProcedureEntry> entries, List<GameObject> items)
    {
        // Template card: its icon centre sits at IconCentre(template) in root space.
        Vector3 iconCentre = IconCentre(levelCardTemplate.transform);
        for (int i = 0; i < entries.Count && i < Columns.Length * Rows.Length; i++)
        {
            var entry = entries[i];
            var card = Instantiate(levelCardTemplate, content);
            card.name = "Procedure_" + entry.scene;
            var target = new Vector3(Columns[i % Columns.Length], Rows[i / Columns.Length], iconCentre.z);
            card.transform.localPosition = levelCardTemplate.transform.localPosition + (target - iconCentre);
            SetText(card.transform, "ButtonText", entry.title);
            SetText(card.transform, "SecondaryText", entry.subtitle);
            Rebind(card, () => Load(entry.scene));
            card.SetActive(false);
            items.Add(card);
        }
    }

    // The main-page "Neuromonitoring · Level-2" card becomes "Surgical · Level-2" and opens the Level 2 page
    // (Neuromonitoring is the first card there).
    private void SetupLevelTwoCard()
    {
        if (content == null) content = transform.Find("InterfaceContent");
        var card = content != null ? content.Find("NetworkingButton") : null;
        if (card == null) return;
        SetText(card, "ButtonText", "Surgical");
        SetText(card, "SecondaryText", "Level-2");
        Rebind(card.gameObject, OpenLevel2);
    }

    // Main page, third slot (where the hidden Replay card sits): "Robotic · Level-3" opens the Level 3 page.
    private void SetupLevelThreeCard()
    {
        if (content == null) content = transform.Find("InterfaceContent");
        if (content == null || content.Find("RoboticButton") != null) return;
        var source = content.Find("NetworkingButton");
        var slot = content.Find("PlaybackButton");
        if (source == null) return;
        var card = Instantiate(source.gameObject, content);
        card.name = "RoboticButton";
        card.transform.localPosition = slot != null
            ? new Vector3(slot.localPosition.x, source.localPosition.y, source.localPosition.z)
            : source.localPosition + new Vector3(0.48f, 0f, 0f);
        SetText(card.transform, "ButtonText", "Robotic");
        SetText(card.transform, "SecondaryText", "Level-3");
        Rebind(card, OpenLevel3);
        card.SetActive(true);
        levelThreeCard = card;
    }

    // "Input: Gloves / Controllers" - a copy of "Exit App" mirrored to the top-right outside the panel.
    private void BuildInputToggle()
    {
        if (content == null) content = transform.Find("InterfaceContent");
        if (content == null || content.Find("InputModeButton") != null) return;
        var quit = content.Find("QuitButton");
        if (quit == null) return;

        var toggle = Instantiate(quit.gameObject, content);
        toggle.name = "InputModeButton";
        Vector3 quitIcon = IconCentre(quit);
        toggle.transform.localPosition = quit.localPosition + (new Vector3(0.30f, quitIcon.y, quitIcon.z) - quitIcon);

        // The circle becomes a status light; the exit icon inside it is hidden.
        var icon = toggle.transform.Find("ButtonAnimatedImage/Animator/Image");
        if (icon != null) icon.gameObject.SetActive(false);
        var circle = toggle.transform.Find("Background/Foreground");
        inputToggleDot = circle != null ? circle.GetComponent<Graphic>() : null;
        inputToggleText = toggle.transform.Find("ButtonText")?.GetComponent<TMP_Text>();
        if (inputToggleText != null)
        {
            inputToggleText.textWrappingMode = TextWrappingModes.NoWrap;
            inputToggleText.overflowMode = TextOverflowModes.Overflow;
            inputToggleText.transform.localPosition += new Vector3(0.035f, 0f, 0f);
        }

        Rebind(toggle, ToggleHandInput);
        RefreshInputToggle();
    }

    private void RefreshInputToggle()
    {
        bool gloves = OramaVR.RokokoMAGES.RokokoInputMode.GlovesEnabled;
        if (inputToggleText != null) inputToggleText.text = gloves ? "Input: Gloves" : "Input: Controllers";
        if (inputToggleDot != null) inputToggleDot.color = gloves ? glovesColor : controllersColor;
    }

    /// <summary>0 = main page, 1 / 2 / 3 = level pages.</summary>
    private void ShowPage(int page)
    {
        if (!built) return;
        bool on = page != 0;
        foreach (var go in levelOneItems) go.SetActive(page == 1);
        foreach (var go in levelTwoItems) go.SetActive(page == 2);
        foreach (var go in levelThreeItems) go.SetActive(page == 3);
        if (levelThreeCard != null) levelThreeCard.SetActive(!on);
        if (backButton != null) backButton.SetActive(on);
        if (levelCardTemplate != null) levelCardTemplate.SetActive(!on);
        if (levelTwoCard != null) levelTwoCard.SetActive(!on);
        if (avatarButton != null) avatarButton.SetActive(!on);
        if (heading != null) heading.text = page == 1 ? level1Heading : page == 2 ? level2Heading : page == 3 ? level3Heading : mainHeading;

        if (container != null)
        {
            if (on)
            {
                // Grow the dark container to hold two rows of cards.
                var toContent = ToContent(container);
                float scaleX = toContent.GetColumn(0).magnitude;
                float scaleY = toContent.GetColumn(1).magnitude;
                container.sizeDelta = new Vector2(ContainerWidth / scaleX, (ContainerTop - ContainerBottom) / scaleY);
                var p = containerPos;
                p.y = (ContainerTop + ContainerBottom) * 0.5f;
                container.localPosition = p;
            }
            else
            {
                container.sizeDelta = containerSize;
                container.localPosition = containerPos;
            }
        }
    }

    private GameObject Child(string path)
    {
        var t = content.Find(path);
        return t != null ? t.gameObject : null;
    }

    // Centre of a button's round icon (its ButtonCircle background), in InterfaceContent space.
    // Uses the local transform chain, not world space: the menu root is scaled from 0 by its entry
    // animation, so world-space maths is degenerate during the first frames.
    private Vector3 IconCentre(Transform button)
    {
        Graphic best = null;
        foreach (var g in button.GetComponentsInChildren<Graphic>(true))
        {
            if (g is Image im && im.sprite != null && im.sprite.name == "ButtonCircle") { best = g; break; }
        }

        if (best == null) best = button.GetComponentInChildren<Graphic>(true);
        if (best == null) return ToContent(button).MultiplyPoint3x4(Vector3.zero);
        return ToContent(best.transform).MultiplyPoint3x4(best.rectTransform.rect.center);
    }

    private Matrix4x4 ToContent(Transform t)
    {
        var m = Matrix4x4.identity;
        for (; t != null && t != content; t = t.parent)
        {
            m = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * m;
        }

        return m;
    }

    private static void SetText(Transform root, string child, string value)
    {
        var t = root.Find(child);
        var tmp = t != null ? t.GetComponent<TMP_Text>() : null;
        if (tmp == null) return;
        tmp.text = value;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
    }

    // Clones carry the template's persistent Inspector call (e.g. ExitGame) - switch those off.
    private static void Rebind(GameObject go, UnityAction action)
    {
        var button = go.GetComponent<Button>();
        if (button == null) return;
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
        {
            button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
        }

        button.onClick.AddListener(action);
    }
}
