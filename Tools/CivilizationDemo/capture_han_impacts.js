// Executed by bake_han_impacts.py inside a browser running the pinned han-mmo modules.
async function captureHanImpact(kind) {
  const tile = 128, pixelsPerMetre = 32, dt = 1 / 60;
  const frameCounts = { Swing: 6, Hit: 18, Heavy: 18, Block: 17, Parry: 20 };
  const ground = document.createElement("canvas"), overlay = document.createElement("canvas");
  ground.width = ground.height = overlay.width = overlay.height = tile;
  const palette = HanPalette.hanPalette(), renderer = new HanRender.PixelRenderer(ground, palette);
  renderer.up = 1;
  const classes = { daobing: HanClasses.makeClass("daobing", palette), dunbing: HanClasses.makeClass("dunbing", palette) };
  const make = (cls, x, heading) => {
    const c = new HanChar.Character({ cls: classes[cls], pos: [x,0,0], heading, mode: "combat" });
    c.clsKey = cls; c.kitKey = "han"; c.id = x < 0 ? 1 : 2;
    c.clothAuthoring = true; c.time = 0; c.update(dt, {});
    return c;
  };
  const swing = kind === "Swing", guard = kind === "Block" || kind === "Parry";
  const attacker = make("daobing", swing ? 0 : -.83, -Math.PI / 2);
  const victim = make(guard ? "dunbing" : "daobing", 0, Math.PI / 2);
  const cast = swing ? [attacker] : [attacker,victim];
  const sounds = [];
  const combat = HanCombat.createCombat({
    all: () => cast, canContact: () => true,
    sound: (name,args) => sounds.push({ name, args, p: [0,0,0] })
  });
  combat.fx.rng = FaceGen.rngFor("ORBIS-Han-hit-v1");
  const attack = kind === "Heavy" ? "atk2" : "atk1";
  attacker.startAction(attack, attacker.M[attack], "full");
  let fired = false;
  for (let i = 0; i < 120 && !fired; i++) {
    attacker.update(dt, {});
    const event = swing ? "swing" : "hit";
    if (!attacker.events.some(e => e.type === event)) { attacker.events.length = 0; continue; }
    attacker.events = attacker.events.filter(e => e.type === event);
    victim.guardOn = guard; victim.guardAge = kind === "Parry" ? 0 : 1;
    combat.resolveEvents(attacker);
    fired = true;
  }
  if (!fired || !sounds.length) throw Error("Missing original character/combat event for " + kind);
  const expected = swing ? "swing" : guard ? "block" : "impact";
  if (!sounds.some(s => s.name === expected)) throw Error(kind+" produced "+JSON.stringify(sounds));
  if (guard && !combat.fx.nums.some(n => n.kind === kind.toLowerCase())) throw Error("Wrong guard result " + kind);
  if (!swing && !guard && !sounds.some(s => s.name === "impact" && !!s.args[1] === (kind === "Heavy")))
    throw Error("Source did not deliver the requested impact strength");

  // Record the same WebAudio graph used by feedback.ingest, without an audio device.
  const sampleRate = 48000, audio = new OfflineAudioContext(1, Math.round(sampleRate * .26), sampleRate);
  const offline = new Proxy(audio, { get(target, key) {
    if (key === "state") return "running";
    const v = Reflect.get(target,key,target);
    return typeof v === "function" ? v.bind(target) : v;
  } });
  window.AudioContext = function () { return offline; };
  const feedback = HanFeedback.create({
    renderer, palette, classes, drawList: new HanBody.DrawList(), overlay, soundEnabled: () => true,
    // The original buildScene still emits the actor's animated blade trail. The Unity actor provides the body.
    emitCharacter: () => ({ snap: [0,0,0] })
  });
  feedback.bind(swing ? [attacker] : [], swing ? attacker : victim);
  feedback.setCamera([0,0,.9]);
  const packet = {};
  for (const key of ["sparks","lines","slashes","rings","dust","nums"]) {
    // Numeric HP belongs to the campaign. Keep the source's actual block and parry glyphs.
    packet[key] = combat.fx[key].filter(e => key !== "nums" || e.kind).map(e =>
      e.follow ? { ...e, follow: e.follow.id, followPos: e.follow.pos.slice() } : e);
  }
  Math.random = FaceGen.rngFor("ORBIS-Han-sample-v1");
  feedback.ingest({ effects: packet, sounds }, id => cast.find(c => c.id === id), victim.id);
  const rendered = await audio.startRendering();
  const pcm = Int16Array.from(rendered.getChannelData(0), n => Math.round(Math.max(-1,Math.min(1,n))*32767));
  const bytes = new Uint8Array(pcm.buffer);
  const wave = btoa(String.fromCharCode(...bytes));
  const canvas = document.createElement("canvas");
  canvas.width = canvas.height = tile;
  const ctx = canvas.getContext("2d");
  const airCamera = renderer.makeCamera([0,0,1.10],tile,tile,{ S:pixelsPerMetre, elev:18 });
  const floorCamera = renderer.makeCamera([0,0,0],tile,tile,{ S:pixelsPerMetre, elev:90 });
  const frames = [];
  function frame(cam, onGround) {
    const fx = feedback.fx, keys = onGround ? ["sparks","lines","slashes","dust","nums"] : ["rings"];
    const hidden = keys.map(key => fx[key]);
    keys.forEach(key => { fx[key] = []; });
    // An empty cast isolates the top-down ring from the weapon's smear.
    if (onGround && swing) feedback.bind([],attacker);
    feedback.render(cam,null,false);
    ctx.putImageData(renderer.readTarget(renderer.target("original-battle",tile,tile)),0,0);
    if (!onGround && guard) ctx.drawImage(overlay,0,0);
    const image = canvas.toDataURL("image/png").split(",")[1];
    keys.forEach((key,i) => { fx[key] = hidden[i]; });
    if (onGround && swing) feedback.bind([attacker],attacker);
    return image;
  }
  for (let i=0;i<frameCounts[kind];i++) {
    frames.push([frame(airCamera,false),frame(floorCamera,true)]);
    for (let tick=0;tick<3;tick++) {
      if (swing) { attacker.update(dt,{}); attacker.events.length=0; }
      feedback.advance(dt);
    }
  }
  return { frames, wave, sounds: sounds.map(s => s.name), attack };
}
