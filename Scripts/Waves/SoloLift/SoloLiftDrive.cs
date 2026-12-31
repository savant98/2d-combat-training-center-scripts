using UnityEngine;

// 승강기 원점에서 입자를 방출해 바퀴가 방향을 바꿔도 먼저 튄 불꽃은 궤적을 유지한다.
internal sealed class SoloLiftDrive
{
    readonly SoloLiftScenery art;
    readonly SoloLiftTraining run;
    readonly Transform deck;
    readonly ParticleSystem sparks;
    readonly SpriteRenderer[] glows = new SpriteRenderer[4];
    readonly System.Random random = new(65);
    SoundHandle grinder, crane;
    float budget, hit, nextRetry;
    int joint;

    public SoloLiftDrive(SoloLiftScenery art, SoloLiftTraining run, Transform deck)
    {
        this.art = art;
        this.run = run;
        this.deck = deck;
        var emitter = new GameObject("WheelSparks");
        emitter.transform.SetParent(deck, false);
        sparks = emitter.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sparks.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.maxParticles = 480;
        var shape = sparks.shape;
        shape.enabled = false;
        var emission = sparks.emission;
        emission.enabled = false;
        var drag = sparks.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 40;
        drag.drag = 1.45f;
        var force = sparks.forceOverLifetime;
        force.enabled = true;
        force.space = ParticleSystemSimulationSpace.Local;
        force.y = -34;
        var noise = sparks.noise;
        noise.enabled = true;
        noise.strength = .13f;
        noise.frequency = 1.2f;
        noise.scrollSpeed = 2.4f;
        noise.quality = ParticleSystemNoiseQuality.Medium;
        var gradient = new Gradient();
        gradient.SetKeys(new[] {
            new GradientColorKey(new Color(1,.97f,.73f),0),
            new GradientColorKey(new Color(1,.59f,.16f),.32f),
            new GradientColorKey(new Color(1,.18f,.03f),1)
        }, new[] { new GradientAlphaKey(1,0), new GradientAlphaKey(.94f,.52f), new GradientAlphaKey(0,1) });
        var lifetime = sparks.colorOverLifetime;
        lifetime.enabled = true;
        lifetime.color = gradient;
        var renderer = emitter.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = art.sparkMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 1.5f;
        renderer.velocityScale = .012f;
        renderer.sortingOrder = 4;
        for (int i = 0; i < glows.Length; i++)
        {
            var node = new GameObject("WheelContact");
            node.transform.SetParent(deck, false);
            var glow = glows[i] = node.AddComponent<SpriteRenderer>();
            glow.sprite = art.lightSpot;
            glow.sortingOrder = 4;
            glow.enabled = false;
        }
    }

    float Range(float min, float max) => Mathf.Lerp(min,max,(float)random.NextDouble());

    public void Update()
    {
        if (run.Speed <= .01f)
        {
            if (sparks.isPlaying || grinder != null || crane != null) Stop();
            return;
        }
        float sn = Mathf.Sin(run.Heading), cs = Mathf.Cos(run.Heading);
        float load = Mathf.Min(1.35f,run.Speed / (cs * 60));
        int index = Mathf.FloorToInt(run.Distance * 42 / 324);
        hit = index != joint ? 1 : Mathf.Max(0,hit - Time.deltaTime * 15);
        joint = index;
        float level = Time.timeScale == 0 ? 0 : .55f * Mathf.Clamp01(load * 1.6f);
        Voice(ref grinder,art.grinder,level*(.42f+.24f*load+.18f*hit),.78f+.26f*load);
        Voice(ref crane,art.crane,level*(.23f+.18f*load),.64f+.37f*load);
        if (Time.unscaledTime >= nextRetry) nextRetry = Time.unscaledTime + .1f;
        if (Time.deltaTime <= 0) return;
        if (!sparks.isPlaying) sparks.Play();
        budget += Time.deltaTime * load * (135 + 80 * hit);
        int count = Mathf.FloorToInt(budget);
        budget -= count;
        const float radius = 27f / 42;
        for (int i = 0; i < 4; i++)
        {
            float side = i < 2 ? -1 : 1, offset = i % 2 == 0 ? radius : -radius;
            var contact = new Vector3(side*(15-radius) + sn*offset + side*radius*cs,
                -54f/42 + cs*offset - side*radius*sn);
            var glow = glows[i];
            glow.enabled = true;
            glow.transform.localPosition = contact;
            glow.transform.localScale = Vector3.one * ((1.8f + hit) / art.lightSpot.bounds.size.x);
            glow.color = new Color(1,.53f,.12f,Mathf.Clamp01(load * Range(.58f,.92f)));
            for (int j = 0; j < count; j++)
            {
                bool chip = random.Next(5) == 0;
                float lateral = side * (chip ? Range(4.5f,12) : Range(-2,4.8f));
                float down = chip ? Range(-2,10) : Range(9,29);
                sparks.Emit(new ParticleSystem.EmitParams {
                    position = contact,
                    velocity = new Vector3(cs*lateral-sn*down,-sn*lateral-cs*down),
                    startLifetime = chip ? Range(.16f,.37f) : Range(.07f,.275f),
                    startSize = Range(.015f,.043f)
                },1);
            }
        }
    }

    void Voice(ref SoundHandle voice, SoundOptions sound, float volume, float pitch)
    {
        if ((voice == null || !voice.IsValid) && volume > 0 && Time.unscaledTime >= nextRetry && SoundManager.Instance != null)
            voice = SoundManager.Instance.PlayLoop(sound,run.Deck,deck);
        if (voice == null || !voice.IsValid) return;
        var source = voice.GetSource();
        source.volume = volume;
        source.pitch = pitch;
    }

    public void Stop()
    {
        grinder?.Stop();
        crane?.Stop();
        grinder = crane = null;
        if (sparks != null) sparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        foreach (var glow in glows) if (glow != null) glow.enabled = false;
    }
}
