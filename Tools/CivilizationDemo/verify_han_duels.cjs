// Run under Node with the exact same source bundle and adapter used by the player.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const dir = path.resolve(__dirname, '../../Assets/ORBIS/Resources/ORBIS/CivilizationDemo/Han');
const ctx = vm.createContext({});
for (const file of ['CombatModule.txt', 'TownDuel.txt']) {
    assert.ok(fs.existsSync(path.join(dir, file)), 'Missing HanRT runtime module ' + file);
    vm.runInContext(fs.readFileSync(path.join(dir, file), 'utf8'), ctx, {filename: file});
}
const api = ctx.OrbisTownCombat;
function play({distance = 1, facing = 0, control, count = 180, seed = 31}) {
    const pair = api.create(seed), events = [], frames = [];
    for (let tick = 0; tick < count; tick++) {
        const input = control ? control(tick, pair) : -1;
        const out = api.step(pair, 1, distance, facing, Math.PI, input);
        frames.push(Array.from(out.slice(0, 4)));
        events.push(...out.slice(4));
    }
    return {events, frames};
}
// Manual control bits for the first/second combatant: attack=1/8, guard=2/16, dodge=4/32.
const once = () => (tick => tick === 0 ? 1 : 0);
const swing = 0, strikes = events => events.filter(e => [3, 5].includes(e));
for (const where of [{distance: 8}, {facing: Math.PI}]) {
    const {events} = play({...where, control: once()});
    assert.deepEqual(events, [swing], 'out of reach or turned away must only swing');
}
const hit = play({control: once()});
assert.equal(strikes(hit.events).length, 1, 'one sword contact');
assert.equal(hit.events.filter(e => e === swing).length, 1, 'one swing');
const frozen = hit.frames.filter((f, i, a) => i && f[2] === 'hurt' && a[i-1][2] === 'hurt' && f[3] === a[i-1][3]);
assert.ok(frozen.length >= 2, 'victim pose should freeze on impact');
const guarded = play({control: tick => (tick === 0 ? 1 : 0) | 16});
assert.ok(guarded.events.includes(7), 'held guard must block');
const parried = play({control: (tick, p) => (tick === 0 ? 1 : 0) | ((p.actors[0].action?.t ?? 0) >= .27 ? 16 : 0)});
assert.ok(parried.events.includes(9), 'late guard must parry');
const evade = play({control: (tick, p) => (tick === 0 ? 1 : 0) | (p.actors[0].action?.t > .23 && !p.actors[1].action ? 32 : 0)});
assert.equal(strikes(evade.events).length, 0, 'invulnerable dodge must evade the blade');
const combo = play({distance: 8, count: 230, control: (tick,p) => {
    const c = p.actors[0], a = c.action;
    return tick === 0 || (a && a.t >= (a.clip.events.combo?.[0] ?? c.tune.comboFrom)) ? 1 : 0;
}});
for (const name of ['atk1','atk2','atk3','atk4','atk5']) assert.ok(combo.frames.some(f => f[0] === name), name);
const a = play({count: 1380}), b = play({count: 1380});
assert.deepEqual(a,b,'same inputs and seed must produce the same duel');
assert.ok(a.events.some(e => e >= 2 && !(e%2)) && a.events.some(e => e >= 2 && e%2), 'both fighters must answer');
assert.ok(a.events.some(e => e >= 6) && a.events.some(e => e >= 2 && e < 6), 'contact must include both injury and defense');
const pair = api.create(7);
const out = api.step(pair,0,1,0,Math.PI,-1);
assert.deepEqual(Array.from(out), ['idleCombat',0,'idleCombat',0], 'paused combat must stay still');
console.log('PASS original HanRT range, arc, single contact, hitstop, held guard, parry, dodge, five strikes, deterministic two-way exchange, pause');
