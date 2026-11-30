// Executed by bake_han_impacts.py inside a browser running the pinned han-mmo modules.
async function captureHanImpact(kind) {
  const tile = 128, pixelsPerMetre = 32, dt = 1 / 60;
  const frameCounts = { Swing: 6, Hit: 18, Heavy: 18, Block: 17, Parry: 20, GuardBreak: 21, Slam: 19 };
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
  const swing = kind === "Swing", guardBreak = kind === "GuardBreak", slam = kind === "Slam";
  const guard = kind === "Block" || kind === "Parry" || guardBreak;
  const attacker = make("daobing", swing ? 0 : -.83, -Math.PI / 2);
  const victim = make(guard ? "dunbing" : "daobing", 0, Math.PI / 2);
  const cast = swing ? [attacker] : [attacker,victim];
  const sounds = [];
  const combat = HanCombat.createCombat({
    all: () => cast, canContact: () => true,
    sound: (name,args) => sounds.push({ name, args, p: [0,0,0] })
  });
  combat.fx.rng = FaceGen.rngFor("ORBIS-Han-hit-v1");
  const attack = slam ? "atk5" : kind === "Heavy" ? "atk2" : "atk1";
  attacker.startAction(attack, attacker.M[attack], "full");
  let fired = false;
  for (let i = 0; i < 120 && !fired; i++) {
    attacker.update(dt, {});
    const event = swing ? "swing" : "hit";
    if (!attacker.events.some(e => e.type === event)) { attacker.events.length = 0; continue; }
    attacker.events = attacker.events.filter(e => e.type === event);
    victim.guardOn = guard; victim.guardAge = kind === "Parry" ? 0 : 1;
    if (guardBreak) victim.stamina = 1;
    if (slam && !attacker.events.some(e => e.name === "atk5" && e.heavy && e.A.slam))
      throw Error("Missing original heavy slam event");
    combat.resolveEvents(attacker);
    fired = true;
  }
  if (!fired || !sounds.length) throw Error("Missing original character/combat event for " + kind);
  const expectedSounds = slam ? ["kill","impact"] : [swing ? "swing" : guard ? "block" : "impact"];
  if (sounds.map(s => s.name).join() !== expectedSounds.join()) throw Error(kind+" produced "+JSON.stringify(sounds));
  if (!swing && !guard && !sounds.some(s => s.name === "impact" && !!s.args[1] === (kind === "Heavy" || slam)))
    throw Error("Source did not deliver the requested impact strength");
  const fx = combat.fx;
  if (guardBreak && (victim.stamina !== 0 || victim.guardOn || !(victim.stagger > 0)))
    throw Error("Guard did not actually break");
  if (slam && (victim.dead || !(victim.hp > 0 && victim.hp < victim.maxHp)))
    throw Error("Slam did not land a nonfatal hit");
  if (guard && ![...fx.sparks,...fx.lines,...fx.rings].every(effect => effect.cyan))
    throw Error("Missing original cyan guard feedback");
  const effects = {
    sparks: fx.sparks.length, radialLines: fx.lines.map(b => b.lines.length), slashes: fx.slashes.length,
    rings: fx.rings.map(r => [r.r,r.age]), dust: fx.dust.length,
    glyphs: fx.nums.filter(n => n.kind).map(n => [n.kind,n.text])
  };

  // Record the same WebAudio graph used by feedback.ingest, without an audio device.
  const sampleRate = 48000, audio = new OfflineAudioContext(1, Math.round(sampleRate * (slam ? .42 : .26)), sampleRate);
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
    // The campaign owns hit points. Named status glyphs keep the source font, color and rise.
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
  const reverseCanvas = document.createElement("canvas");
  reverseCanvas.width = reverseCanvas.height = tile;
  const reverseCtx = reverseCanvas.getContext("2d");
  const airCamera = renderer.makeCamera([0,0,1.10],tile,tile,{ S:pixelsPerMetre, elev:18 });
  const floorPixelsPerMetre = slam ? 20 : pixelsPerMetre;
  const floorCamera = renderer.makeCamera([0,0,0],tile,tile,{ S:floorPixelsPerMetre, elev:90 });
  const frames = [], reverseAir = [];
  const png = cv => cv.toDataURL("image/png").split(",")[1];
  function frame(cam, onGround) {
    const fx = feedback.fx, keys = onGround ? ["sparks","lines","slashes","dust","nums"] : ["rings"];
    const hidden = keys.map(key => fx[key]);
    keys.forEach(key => { fx[key] = []; });
    // An empty cast isolates the top-down ring from the weapon's smear.
    if (onGround && swing) feedback.bind([],attacker);
    feedback.render(cam,null,false);
    ctx.putImageData(renderer.readTarget(renderer.target("original-battle",tile,tile)),0,0);
    if (!onGround && packet.nums.length) {
      // Reverse contact geometry for screen-left attacks while keeping the Chinese character upright.
      reverseCtx.clearRect(0,0,tile,tile);
      reverseCtx.setTransform(-1,0,0,1,tile,0);
      reverseCtx.drawImage(canvas,0,0);
      reverseCtx.resetTransform();
      reverseCtx.drawImage(overlay,0,0);
      reverseAir.push(png(reverseCanvas));
      ctx.drawImage(overlay,0,0);
    }
    const image = png(canvas);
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
  return { frames, reverseAir, floorExtent: tile / floorPixelsPerMetre, wave, sounds: sounds.map(s => s.name), attack, effects };
}
