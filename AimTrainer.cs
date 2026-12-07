using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class AimTrainer : MonoBehaviour
{
    [SerializeField] Shader surfaceShader; // Keep the shader in builds
    enum Page { Start, Instructions, Playing, Paused, Results }
    class Ball
    {
        public GameObject gameObject;
        public Material material;
        public Vector3 origin;
        public Color color;
        public float age;
        public bool hit, moving;
    }
    readonly Ball[] balls = { new Ball { color = Color.cyan, moving = true }, new Ball { color = Color.green } };
    Page page, instructionsReturn;
    Camera view;
    Material shotMaterial, roomMaterial;
    AudioSource audioSource;
    AudioClip hitSound, timeoutSound;
    float yaw, pitch, remaining, nextShot;
    int score, shots, highScore;
    Vector2 menuPointer;
    [System.NonSerialized]
    GUIStyle titleStyle, textStyle, buttonStyle, crosshairStyle;

    void Start()
    {
        Time.timeScale = 1;
        SetPage(Page.Start);
        view = new GameObject("Aim camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        view.tag = "MainCamera";
        view.transform.position = new Vector3(0, 2, -8);
        view.fieldOfView = 65;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = new Color(.025f, .035f, .06f);
        var light = new GameObject("Room light", typeof(Light)).GetComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.3f;
        light.transform.rotation = Quaternion.Euler(45, -30, 0);
        RenderSettings.ambientLight = Color.gray;
        roomMaterial = MakeMaterial(new Color(.12f, .16f, .23f));
        foreach (var ball in balls) ball.material = MakeMaterial(ball.color);
        shotMaterial = MakeMaterial(Color.yellow);
        Box("Floor", new Vector3(0, -.15f, 5), new Vector3(22, .3f, 30));
        Box("Back wall", new Vector3(0, 4, 16), new Vector3(22, 8, .3f));
        Box("Left wall", new Vector3(-11, 4, 5), new Vector3(.3f, 8, 22));
        Box("Right wall", new Vector3(11, 4, 5), new Vector3(.3f, 8, 22));
        Box("Ceiling", new Vector3(0, 8, 5), new Vector3(22, .3f, 30));
        audioSource = gameObject.AddComponent<AudioSource>();
        hitSound = Tone("Target hit", 880);
        timeoutSound = Tone("Target escaped", 220);
    }

    Material MakeMaterial(Color color)
    {
        var material = new Material(surfaceShader != null ? surfaceShader : Shader.Find("Universal Render Pipeline/Lit"));
        material.color = color;
        return material;
    }

    void Box(string objectName, Vector3 position, Vector3 size)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = objectName;
        box.transform.SetPositionAndRotation(position, Quaternion.identity);
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = roomMaterial;
    }

    static AudioClip Tone(string clipName, float frequency)
    {
        var samples = new float[4410];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * i / 44100) * .25f * (1f - (float)i / samples.Length);
        var clip = AudioClip.Create(clipName, samples.Length, 1, 44100, false);
        clip.SetData(samples, 0);
        return clip;
    }

    void SetPage(Page next)
    {
        page = next;
        Time.timeScale = next == Page.Paused || next == Page.Instructions ? 0 : 1;
        Cursor.lockState = next == Page.Playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = next != Page.Playing;
    }

    void BeginRound()
    {
        ClearRound();
        score = shots = 0;
        remaining = 30;
        yaw = pitch = nextShot = 0;
        view.transform.rotation = Quaternion.identity;
        SetPage(Page.Playing);
        SpawnTarget();
    }

    void SpawnTarget()
    {
        SpawnBall(0);
        SpawnBall(1);
    }

    void SpawnBall(int index)
    {
        var ball = balls[index];
        var other = balls[1 - index];
        ball.age = 0;
        ball.hit = false;
        ball.material.color = ball.color;
        for (int attempt = 0; attempt < 32; attempt++)
        {
            ball.origin = new Vector3(Random.Range(-4f, 4f), Random.Range(1.2f, 4.5f), Random.Range(5f, 11f));
            if (other.gameObject == null) break;
            ball.origin.z = other.origin.z;
            var moving = ball.moving ? ball.origin : other.origin;
            var stationary = ball.moving ? other.origin : ball.origin;
            var closest = new Vector3(Mathf.Clamp(stationary.x, moving.x - 1.8f, moving.x + 1.8f), moving.y, moving.z);
            // Keep the full movement path clear
            if (Vector3.Distance(stationary, closest) >= 1.6f) break;
            if (attempt == 31) ball.origin = other.origin + Vector3.up * (other.origin.y < 2.85f ? 1.6f : -1.6f);
        }
        ball.gameObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.gameObject.name = ball.moving ? "Moving target" : "Stationary target";
        ball.gameObject.transform.position = ball.origin;
        ball.gameObject.transform.localScale = Vector3.one * 1.1f;
        ball.gameObject.GetComponent<Renderer>().sharedMaterial = ball.material;
        ball.gameObject.AddComponent<Rigidbody>().isKinematic = true;
    }

    void Update()
    {
        if (page != Page.Playing && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            var position = Mouse.current.position.ReadValue();
            menuPointer = new Vector2(position.x * 1920 / Screen.width, (Screen.height - position.y) * 1080 / Screen.height);
            HandleMenuClick();
            return;
        }
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (page == Page.Playing) SetPage(Page.Paused);
            else if (page == Page.Paused) SetPage(Page.Playing);
            else if (page == Page.Instructions) SetPage(instructionsReturn);
        }
        if (page != Page.Playing) return;
        remaining = Mathf.Max(0, remaining - Time.deltaTime);
        if (remaining == 0)
        {
            ClearRound();
            SetPage(Page.Results);
            return;
        }
        foreach (var ball in balls)
        {
            if (ball.gameObject == null || ball.hit) continue;
            ball.age += Time.deltaTime;
            ball.material.color = ball.age > 4.5f ? new Color(1, .4f, .1f) : ball.color;
            if (ball.age >= 6)
            {
                audioSource.PlayOneShot(timeoutSound);
                Destroy(ball.gameObject);
                SpawnBall(System.Array.IndexOf(balls, ball));
            }
        }
        if (Mouse.current == null) return;
        var delta = Mouse.current.delta.ReadValue() * .1f;
        yaw = Mathf.Clamp(yaw + delta.x, -65, 65);
        pitch = Mathf.Clamp(pitch - delta.y, -35, 35);
        view.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
        if (!Mouse.current.leftButton.wasPressedThisFrame || Time.time < nextShot) return;
        Fire();
    }

    void Fire()
    {
        nextShot = Time.time + .12f;
        shots++;
        var shot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shot.name = "Projectile";
        shot.transform.position = view.transform.position + view.transform.forward * .6f;
        shot.transform.localScale = Vector3.one * .16f;
        shot.GetComponent<Renderer>().sharedMaterial = shotMaterial;
        var body = shot.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity = view.transform.forward * 65;
        shot.AddComponent<AimProjectile>().owner = this;
        Destroy(shot, 2);
    }

    void FixedUpdate()
    {
        if (page != Page.Playing) return;
        foreach (var ball in balls)
            if (ball.moving && ball.gameObject != null && !ball.hit)
                ball.gameObject.GetComponent<Rigidbody>().MovePosition(ball.origin + Vector3.right * Mathf.Sin(ball.age * 1.7f) * 1.8f);
    }

    public void Hit(GameObject other)
    {
        if (page != Page.Playing) return;
        var ball = System.Array.Find(balls, item => item.gameObject == other);
        if (ball == null || ball.hit) return;
        ball.hit = true;
        score++;
        highScore = Mathf.Max(highScore, score);
        ball.gameObject.GetComponent<Collider>().enabled = false;
        ball.material.color = Color.white;
        audioSource.PlayOneShot(hitSound);
        StartCoroutine(ReplaceTarget(ball));
    }

    IEnumerator ReplaceTarget(Ball ball)
    {
        yield return new WaitForSeconds(.15f);
        Destroy(ball.gameObject);
        SpawnBall(System.Array.IndexOf(balls, ball));
    }

    void ClearRound()
    {
        StopAllCoroutines();
        foreach (var ball in balls)
        {
            if (ball.gameObject != null) Destroy(ball.gameObject);
            ball.gameObject = null;
        }
        foreach (var shot in FindObjectsByType<AimProjectile>(FindObjectsSortMode.None)) Destroy(shot.gameObject);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && page == Page.Playing) SetPage(Page.Paused);
    }

    void OnDisable()
    {
        Time.timeScale = 1;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void OnDestroy()
    {
        Destroy(roomMaterial);
        foreach (var ball in balls) Destroy(ball.material);
        Destroy(shotMaterial);
        Destroy(hitSound);
        Destroy(timeoutSound);
    }

    bool Clicked(float y) => new Rect(710, y, 500, 65).Contains(menuPointer);

    void HandleMenuClick()
    {
        if (page == Page.Instructions)
        {
            if (Clicked(700)) SetPage(instructionsReturn);
            return;
        }
        if (Clicked(510))
        {
            if (page == Page.Paused) SetPage(Page.Playing);
            else BeginRound();
        }
        else if (Clicked(600))
        {
            instructionsReturn = page;
            SetPage(Page.Instructions);
        }
        else if (page != Page.Start && Clicked(690))
        {
            ClearRound();
            SetPage(Page.Start);
        }
    }

    void OnGUI()
    {
        if (titleStyle == null || textStyle == null || buttonStyle == null || crosshairStyle == null || titleStyle.fontSize != 52 || textStyle.fontSize != 28)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 52, alignment = TextAnchor.MiddleCenter };
            textStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 28 };
            crosshairStyle = new GUIStyle(textStyle) { fontSize = 36 };
        }
        titleStyle.normal.textColor = textStyle.normal.textColor = buttonStyle.normal.textColor = crosshairStyle.normal.textColor = Color.white;
        GUI.color = GUI.contentColor = Color.white;
        GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / 1920f, Screen.height / 1080f, 1));
        if (page == Page.Playing || page == Page.Paused)
        {
            GUI.Label(new Rect(40, 25, 340, 65), "Score: " + score, textStyle);
            GUI.Label(new Rect(710, 25, 500, 65), "High score: " + highScore, textStyle);
            GUI.Label(new Rect(1540, 25, 340, 65), "Time: " + Mathf.CeilToInt(remaining), textStyle);
            if (page == Page.Playing) GUI.Label(new Rect(940, 516, 40, 48), "+", crosshairStyle);
        }
        if (page == Page.Playing) return;
        GUI.Box(new Rect(535, 260, 850, 560), "");
        string heading = page == Page.Start ? "AIM ROOM" : page == Page.Instructions ? "HOW TO PLAY" : page == Page.Paused ? "PAUSED" : "ROUND COMPLETE";
        GUI.Label(new Rect(570, 285, 780, 90), heading, titleStyle);
        if (page == Page.Instructions)
        {
            GUI.Label(new Rect(590, 385, 740, 280), "Mouse: aim     Left click: shoot\nEscape: pause / resume\n\nBlue targets move and green targets stay still.\nHit either for 1 point. Orange targets will escape!\nScore as much as you can in 30 seconds.", textStyle);
            Button("Back", 700);
            return;
        }
        string summary = page == Page.Results ? $"Score: {score}    Shots: {shots}\nAccuracy: {(shots == 0 ? 0 : 100f * score / shots):0}%\nHigh score: {highScore}" : $"30 seconds. Moving targets. Beat your score.\nHigh score: {highScore}";
        GUI.Label(new Rect(590, 385, 740, 100), summary, textStyle);
        Button(page == Page.Paused ? "Resume" : page == Page.Results ? "Play Again" : "Start", 510);
        Button("Instructions", 600);
        if (page != Page.Start) Button("Main Menu", 690);
    }

    // Read menu clicks through the Input System
    void Button(string label, float y) => GUI.Box(new Rect(710, y, 500, 65), label, buttonStyle);
}
