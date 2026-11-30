// Read Han RT's own clips, solver and draw primitives. Output model-space matrices
// in the same order as the ORBIS infantry skins, with no navigation root travel.
"use strict";
const path = require("node:path");
const assert = require("node:assert/strict");
const src = path.resolve(process.argv[2], "game/apps/web/src/han3d");
const recoil = Number(process.argv[3] || 0), recoilSide = Number(process.argv[4] || 1);
const H = require(path.join(src, "core.js"));
const B = require(path.join(src, "body.js"));
const HC = require(path.join(src, "character.js"));
const CL = require(path.join(src, "classes.js"));
const pal = require(path.join(src, "palette.js")).hanPalette();
const clothes = CL.makeClass("pingmin", pal);
const dao = CL.makeClass("daobing", pal);
const shield = CL.makeClass("dunbing", pal);
const dl = new B.DrawList();
const { V } = H;
const cols = (frame, origin = frame.o) => [0, 1, 2].map(i => frame.R.map(r => r[i])).concat([origin]);
// Han RT +Y is ORBIS +Z. The bind and animated matrices use the same axis swap.
const rows = a => [0, 2, 1].map(i => a.map(v => v[i])).concat([[0, 0, 0, 1]]);
const fromUnity = a => [a[0], a[2], a[1]];
function capture(pose, bind) {
  dl.clear();
  B.buildCharacter(dl, pose, clothes.cos, clothes.look, null, false, false, clothes);
  assert(dl.nEll >= 35);
  const matrices = [];
  for (let i = 0; i < 35; i++) {
    matrices.push(rows([4, 8, 12, 0].map(off => dl.ell.subarray(i * 32 + off, i * 32 + off + 3))));
  }
  const head = rows(cols(pose.fr.head));
  matrices.push(head, head, head); // FaceGen head and its two rigid eyes.
  if (bind) {
    // The cultural shield was modelled upright, facing along (-.435, 0, .90).
    // In Han's shieldProp local X spans the face, local Z goes up, and Y points out.
    const x = V.norm([.90, .435, 0]), y = [-x[1], x[0], 0];
    matrices.push(rows([x, y, [0, 0, 1], fromUnity([-.248, .984, .117])]));
    const bottom = fromUnity([.302, .368, -.058]), top = fromUnity([.324, 1.744, .084]);
    const grip = V.lerp(bottom, top, (.771 - .368) / (1.744 - .368));
    matrices.push(rows(cols(H.frameFromAxis(grip, V.sub(top, bottom), [1, 0, 0]))));
  } else {
    // The original shieldProp and bladeSegment both attach to these hand frames.
    const left = pose.fr.handL;
    matrices.push(rows(cols(left, left.p([0, .035, .02]))), rows(cols(pose.fr.handR)));
  }
  return matrices;
}

const civilian = new HC.Character({ cls: clothes, look: clothes.look, mode: "peace" });
civilian.clothAuthoring = true;
civilian.time = 0;
const bind = capture(civilian.pose(0), true);
const output = [];
const chain = new HC.Character({cls: dao}).M.chain;
assert.deepEqual(chain, ["atk1", "atk2", "atk3", "atk4", "atk5"]);
for (const name of [...chain, "dashAtk", "spinAtk", "hurt", "guard", "block", "idleCombat", "dodge", "dodgeBack", "death"]) {
  const cls = name === "block" ? shield : dao;
  const ch = new HC.Character({ cls, look: cls.look, mode: "combat" });
  ch.clothAuthoring = true;
  ch.rec = recoil;
  ch.recSide = recoilSide;
  const idle = name === "guard" || name === "idleCombat";
  const clip = idle ? ch.M.idleCombat : ch.M[name];
  const rate = idle ? 15 : 60;
  const intervals = Math.ceil(clip.duration * rate);
  const frames = [];
  for (let i = 0; i <= intervals; i++) {
    const t = i * clip.duration / intervals;
    ch.time = t;
    ch.guardK = name === "guard" ? 1 : 0;
    ch.action = idle ? null : { name, clip, t, mask: "full" };
    frames.push(capture(ch.pose(0), false));
  }
  output.push({ name, duration: clip.duration, loop: idle, frames });
}
process.stdout.write(JSON.stringify({ bind, clips: output }));
