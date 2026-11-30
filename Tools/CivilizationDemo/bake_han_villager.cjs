// Rebuild: node Tools/CivilizationDemo/bake_han_villager.cjs D:/han_rt
// Compare a fresh bake with the checked-in files by adding --check. Node built-ins only.
"use strict";
const fs = require("node:fs");
const path = require("node:path");
const crypto = require("node:crypto");
const assert = require("node:assert/strict");
const source = path.resolve(process.argv[2] || "D:/han_rt");
const target = path.resolve(__dirname, "../../Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han/Pingmin.bytes");
const manifest = path.join(__dirname, "HanTownVillager.source.json");
const fromSource = (name) => require(path.join(source, "src", name + ".js"));
const H = fromSource("core"), B = fromSource("body"), HC = fromSource("character");
const CL = fromSource("classes"), HH = fromSource("head"), FG = fromSource("facegen-core");
const { V } = H;
const pal = fromSource("palette").hanPalette();
const cls = CL.makeClass("pingmin", pal);
const cos = { ...cls.cos, skin: pal.id("skin_2") };
const look = { ...cls.look };
assert(cls.noWeapon && cls.noAttack && cls.headgear);

// Fixed export IDs let the shared material vary the complexion, tunic and headgear.
const pigments = ["skin_0", "skin_1", "skin_2", "skin_3", "skin_4", "hair", "hemp",
  "hemp_dk", "wraps", "wraps_dk", "straw", "shoes", "trousers", "belt", "band",
  "d_bronze3", "d_collar_in", "d_collar_out", "d_trim1", "iris", "lip", "leather"];
const rowFor = new Map(pigments.map((name, row) => [pal.id(name), row]));
function pigment(sourceId) {
  assert(rowFor.has(sourceId), "Unmapped palette entry " + pal.names[sourceId]);
  return rowFor.get(sourceId);
}

// The distributed HTML embeds the original GLB, FaceGen configuration and morph deltas.
const html = fs.readFileSync(path.join(source, "han_rt.html"), "utf8");
function embedded(id) {
  const start = html.indexOf(' id="' + id + '">');
  assert(start !== -1, "Missing embedded resource " + id);
  return html.slice(html.indexOf(">", start) + 1, html.indexOf("</script>", start)).trim();
}
function bufferFrom64(id) {
  const b = Buffer.from(embedded(id), "base64");
  return b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength);
}
const cfg = JSON.parse(embedded("cfg-json"));
const kit = new HH.HeadKit(new FG.FaceModel(FG.parseGLB(bufferFrom64("glb-b64")), cfg,
  bufferFrom64("pack-b64")), cfg);
const seed = "ORBIS-pingmin#006";
const face = FG.npcFromSeed(seed, {}, cfg);
const eyes = FG.rngFor(seed + ":eyes");
face.params.eye_open = H.clamp((face.params.eye_open || 0) + .45 + (eyes() - .5) * .3, -.6, 1);
face.params.eye_size = H.clamp((face.params.eye_size || 0) + .3 + (eyes() - .5) * .16, -.6, 1);
face.params.eyelid_crease = H.clamp(.75 + eyes() * .25, 0, 1);
const head = kit.build(face, false);

// World-space metre axes in Han RT are X right, Y forward and Z up. Translation is
// taken out only for navigation, retaining the source's pelvis sway and ground contact.
const unity = (p) => [p[0], p[2], p[1]];
const xyz = (a, i) => [a[i], a[i + 1], a[i + 2]];
const point = (m, p) => [0, 1, 2].map((i) => m[3][i] + m[0][i] * p[0] + m[1][i] * p[1] + m[2][i] * p[2]);
function inverseRows(m) {
  const x = V.cross(m[1], m[2]), y = V.cross(m[2], m[0]), z = V.cross(m[0], m[1]);
  const determinant = V.dot(m[0], x);
  assert(Math.abs(determinant) > 1e-12, "Collapsed source primitive");
  return [x, y, z].map((axis) => V.mul(axis, 1 / determinant));
}
function relativeRows(m, rest) {
  const inv = rest.inverse, rows = [];
  for (let axis = 0; axis < 3; axis++) {
    const row = [0, 1, 2].map((i) => m[0][axis] * inv[0][i] + m[1][axis] * inv[1][i] + m[2][axis] * inv[2][i]);
    rows.push(...row, m[3][axis] - V.dot(row, rest.origin));
  }
  return rows;
}

// Weld coincident poles and the 0/2pi seam of renderer.js sphereMesh(14,10).
function unitSphere() {
  const vertices = [[0, 0, 1]], tris = [];
  const around = 14, rings = 10;
  const at = (j, i) => j === 0 ? 0 : j === rings ? vertices.length - 1 : 1 + (j - 1) * around + i % around;
  for (let j = 1; j < rings; j++) {
    const a = Math.PI * j / rings;
    for (let i = 0; i < around; i++) {
      const b = 2 * Math.PI * i / around;
      vertices.push([Math.sin(a) * Math.cos(b), Math.sin(a) * Math.sin(b), Math.cos(a)]);
    }
  }
  vertices.push([0, 0, -1]);
  for (let j = 0; j < rings; j++) for (let i = 0; i < around; i++) {
    if (j > 0) tris.push(at(j, i), at(j + 1, i), at(j, i + 1));
    if (j < rings - 1) tris.push(at(j, i + 1), at(j + 1, i), at(j + 1, i + 1));
  }
  return { vertices, normals: vertices, tris };
}
const sphere = unitSphere();
const tri = { vertices: [[0, 0, 0], [1, 0, 0], [0, 1, 0]], normals: [[0, 0, 1], [0, 0, 1], [0, 0, 1]], tris: [0, 1, 2] };
const arrays3 = (a) => Array.from({ length: a.length / 3 }, (_, i) => xyz(a, 3 * i));
const headShape = { vertices: arrays3(head.lodPos), normals: arrays3(head.lodNrm), tris: kit.lod.idx };
const headLoc = arrays3(kit.lodLoc);
const zero = [0, 0, 0];
const dl = new B.DrawList();
const records = [], indices = [], parts = [], animation = [];
const lower = [Infinity, Infinity, Infinity], upper = lower.map(() => -Infinity);
let boundsSamples = [], shapeCount = null;

function capture(ch) {
  const pose = ch.lastPose, output = [], first = !animation.length;
  dl.clear();
  // NPC crowd LOD uses the simulated skirt ring and the original head cluster mesh.
  B.buildCharacter(dl, pose, cos, look, ch.cloth, false, false, cls, { inHand: false, ch, drawAmt: 0 });
  const counts = [dl.nEll, dl.nTri, dl.nLine];
  if (shapeCount) assert.deepEqual(counts, shapeCount);
  else shapeCount = counts;

  function add(shape, sourceMatrix, front, back, pattern = 0, getLoc = null, argument = 0) {
    const handle = output.length;
    const m = sourceMatrix.map(unity);
    m[3] = unity(V.sub(sourceMatrix[3], ch.pos));
    if (first) {
      const inverse = inverseRows(m);
      parts.push({ inverse, origin: m[3] });
      const base = records.length / 14;
      // The source-to-Unity axis swap changes handedness. Keep the clockwise
      // Unity front face on the same side as the original outward normal.
      for (let j = 0; j < shape.tris.length; j += 3) {
        indices.push(base + shape.tris[j], base + shape.tris[j + 2], base + shape.tris[j + 1]);
      }
      const locations = [];
      for (let i = 0; i < shape.vertices.length; i++) {
        const v = shape.vertices[i], n = shape.normals[i], skin = point(m, v);
        let normal = V.norm([0, 1, 2].map((j) => n[0] * inverse[0][j] + n[1] * inverse[1][j] + n[2] * inverse[2][j]));
        // The source clustered head includes a few isolated/zero-area sample normals.
        if (V.len(normal) < .5) normal = [0, 1, 0];
        records.push(...skin, ...normal, handle, pigment(front), pigment(back), pattern,
          ...(getLoc ? getLoc(v, i) : zero), argument);
        locations.push(v);
      }
      boundsSamples.push(locations);
    }
    for (const v of boundsSamples[handle]) {
      const p = point(m, v);
      for (let j = 0; j < 3; j++) {
        lower[j] = Math.min(lower[j], p[j]);
        upper[j] = Math.max(upper[j], p[j]);
      }
    }
    output.push(relativeRows(m, parts[handle]));
  }

  for (let i = 0; i < dl.nEll; i++) {
    const a = dl.ell, o = i * 32, material = a[o + 3], pattern = a[o + 11];
    const m = [xyz(a, o + 4), xyz(a, o + 8), xyz(a, o + 12), xyz(a, o)];
    const origin = xyz(a, o + 16), axes = [20, 24, 28].map((off) => xyz(a, o + off));
    const loc = (v) => axes.map((axis) => V.dot(axis, V.sub(point(m, v), origin)));
    add(sphere, m, material, material, pattern === B.SH.WRAPS ? 1 : pattern === B.SH.CUFF ? 2 : 0,
      pattern === B.SH.WRAPS || pattern === B.SH.CUFF ? loc : null, pattern === B.SH.CUFF ? a[o + 23] - .032 : 0);
  }
  for (let i = 0; i < dl.nTri; i++) {
    const a = dl.tri, o = i * 30, p = xyz(a, o);
    const m = [V.sub(xyz(a, o + 10), p), V.sub(xyz(a, o + 20), p), xyz(a, o + 3), p];
    add(tri, m, a[o + 6], a[o + 7], a[o + 6] === cos.straw ? 4 : 0);
  }
  // Model source 54 px/m strokes as narrow 3D ellipsoids centred on the source
  // endpoints. This preserves trim, crossed collar and pupil strokes from every angle.
  function stroke(a, b, radius, material, hat) {
    const delta = V.sub(b, a), length = V.len(delta), fr = H.frameFromAxis(V.lerp(a, b, .5), delta, [1, 0, 0]);
    const axis = (i) => fr.R.map((row) => row[i]);
    const m = [V.mul(axis(0), radius), V.mul(axis(1), radius),
      V.mul(axis(2), length * .5 + radius * .52), fr.o];
    add(strokeSphere, m, material, material, hat ? 4 : 0);
  }
  for (let i = 0; i < dl.nLine; i++) {
    const a = dl.line, o = i * 12;
    const radius = (a[o + 10] || a[o + 7] / 54) * .46;
    stroke(xyz(a, o), xyz(a, o + 4), radius, a[o + 3], a[o + 11] === B.G.HEAD);
  }
  const hm = HH.headMatrix(pose.fr.head);
  add(headShape, [xyz(hm, 0), xyz(hm, 4), xyz(hm, 8), xyz(hm, 12)], cos.skin, cos.skin,
    3, (_, i) => headLoc[i]);
  for (const p of head.eyeDots) {
    const end = [p[0] + Math.sign(p[0]) * .004, p[1], p[2] + .001];
    stroke(HH.hanToWorld(pose.fr.head, p), HH.hanToWorld(pose.fr.head, end), .0075, pal.id("iris"), false);
  }
  assert.equal(parts.length, output.length);
  animation.push(output.flat());
}

// Source polylines have round, one-pixel coverage. A low-resolution spindle gives
// the equivalent at village viewing distance without adding camera-facing geometry.
const strokeSphere = { vertices: [[0, 0, -1], [1, 0, 0], [0, 1, 0], [-1, 0, 0],
  [0, -1, 0], [0, 0, 1]], tris: [0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1] };
strokeSphere.normals = strokeSphere.vertices;

// Pingmin has no labour clip. Add a two-handed ground-level working gesture using
// the same Clip, two-bone hand IK, joint limits and cloth integrator as the source.
const rest = H.cloneC(cls.motion.PEACE);
const work = new H.Clip([[0, rest], [.48, {
  root: [.012, .016, .864], spine: [-5, 20, -2], head: [7, 8, 0],
  hR: [.14, .285, -.105], hL: [-.13, .22, -.13], grip: [.3, .25],
}], [1.02, {
  root: [.018, .046, .815], spine: [-4, 32, -3], head: [3, 5, 1],
  hR: [.09, .35, -.155], hL: [-.095, .29, -.18], grip: [.8, .9],
}], [1.52, {
  root: [.008, .012, .88], spine: [5, 10, 1], head: [-6, 3, 0],
  hR: [.18, .21, -.065], hL: [-.13, .16, -.06], grip: [.7, .8],
}], [2, rest]], 2, { base: rest, loop: true, tension: .35 });

const clips = [
  { name: "Idle", duration: cls.motion.idlePeace.duration, fps: 12, origin: "MOTION_CIVIL.idlePeace" },
  { name: "Walk", duration: cls.motion.wg.period, fps: 20, origin: "MOTION_CIVIL.wg.body + civilArms(walkArms)" },
  { name: "Work", duration: work.duration, fps: 15, origin: "ORBIS work gesture on the Han civilian rig" },
];
for (const clip of clips) {
  clip.first = animation.length;
  const ch = new HC.Character({ cls, look, mode: "peace" });
  const walking = clip.name === "Walk";
  ch.speed = walking ? cls.motion.wg.speed : 0;
  ch.clothStep = 1 / 60;
  if (clip.name === "Work") ch.locomotion = () => work.sample(ch.time);
  const steps = Math.round(clip.duration * 60);
  for (let tick = -2 * steps; tick < steps; tick++) {
    const time = tick / 60, phaseTime = ((tick % steps) + steps) % steps / 60;
    ch.phase = phaseTime / clip.duration;
    ch.time = phaseTime;
    ch.pos = [0, ch.speed * time, 0];
    ch.pose(1 / 60);
    if (tick >= 0 && tick % (60 / clip.fps) === 0) capture(ch);
  }
  clip.samples = animation.length - clip.first;
  assert.equal(clip.samples, clip.duration * clip.fps);
}

const vertCount = records.length / 14;
assert(vertCount < 65536);
const header = Buffer.alloc(52 + 12 * clips.length);
header.write("HNV1");
[vertCount, indices.length, parts.length, animation.length, pigments.length, clips.length]
  .forEach((v, i) => header.writeUInt32LE(v, 4 + 4 * i));
[...lower, ...upper].forEach((v, i) => header.writeFloatLE(v, 28 + 4 * i));
clips.forEach((c, i) => {
  const o = 52 + 12 * i;
  header.writeUInt32LE(c.first, o); header.writeUInt32LE(c.samples, o + 4); header.writeFloatLE(c.duration, o + 8);
});
const palette = Buffer.from(pigments.flatMap((name) => pal.ramps[pal.id(name)].flatMap((rgb) =>
  [...rgb, pal.metal[pal.id(name)] ? 255 : 0])));
const typed = (T, a) => Buffer.from(T.from(a).buffer);
const baked = Buffer.concat([header, palette, typed(Float32Array, records), typed(Uint16Array, indices),
  ...animation.map((frame) => typed(Float32Array, frame))]);
const sha = (b) => crypto.createHash("sha256").update(b).digest("hex");
const inputs = ["han_rt.html", ...["core", "body", "character", "cloth_fast", "classes", "daobing", "head",
  "facegen-core", "palette", "renderer", "app"].map((file) => "src/" + file + ".js")];
const report = {
  source: "Han RT, class pingmin. FaceGen Han_Head_v1 crowd LOD, original garments, douli and sash.",
  command: "node Tools/CivilizationDemo/bake_han_villager.cjs <han_rt directory> [--check]",
  check: "python Tools/CivilizationDemo/verify_han_villager.py (requires NumPy)",
  space: "Metres, feet at ground, Unity +Y up and +Z forward. Navigation supplies root travel.",
  renderer: "Original pigment ramps. The base pigment receives the town's geographic light; character pixels, fabric patterns and a distance-scaled ink silhouette preserve the Han RT look.",
  animation: "Source joint poses and 60 Hz source cloth integration; each loop is warmed for two full periods before sampling.",
  faceSeed: seed, headVertices: kit.lod.n, headTriangles: kit.lod.idx.length / 3,
  sourceEllipsoids: shapeCount[0], sourceClothAndHatTriangles: shapeCount[1], sourceLineSegments: shapeCount[2],
  meshVertices: vertCount, meshTriangles: indices.length / 3, animationHandles: parts.length,
  clips, pigmentRows: pigments, boundsMin: lower, boundsMax: upper,
  sourceSha256: Object.fromEntries(inputs.map((s) => [s, sha(fs.readFileSync(path.join(source, s)))])),
  bakedBytes: baked.length, bakedSha256: sha(baked),
};
const reportBytes = Buffer.from(JSON.stringify(report, null, 2) + "\n");
if (process.argv.includes("--check")) {
  assert(baked.equals(fs.readFileSync(target)), "Baked mesh or pose atlas differs");
  assert.equal(fs.readFileSync(manifest, "utf8").replace(/\r\n/g, "\n"), reportBytes.toString(), "Provenance differs");
} else {
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.writeFileSync(target, baked); fs.writeFileSync(manifest, reportBytes);
}
console.log(JSON.stringify({ vertices: vertCount, triangles: indices.length / 3, handles: parts.length,
  samples: animation.length, bytes: baked.length, sha256: report.bakedSha256 }));
