# HAXBALL PHYSICS TEST SCENARIO MATRIX
## Comprehensive Test Coverage for HB_Ball and HB_PlayerKick

---

## PHILOSOPHY

These tests encode **realistic Haxball-like gameplay behavior**, not just mathematical edge cases.

**Core Principles:**
- NO magnetic attraction when player is near but not overlapping
- Dribbling: smooth forward motion, ball stays ahead of pushing player
- Release: ball detaches naturally and slows down with friction
- Wall pinning: controlled hold without strong bounce-back
- Kicks: strong directional impulse, realistic wall bounces
- Anti-magnetism: distance trends, velocity directions, tolerances over exact values

---

## A. BALL ALONE (NO PLAYERS)

### A1: Friction / Damping
**Scenario:** Ball kicked once, then left alone  
**Real Haxball:** Ball slows down smoothly over time, no sudden speed changes  
**Allowed:** Small numeric drift due to float precision  
**Forbidden:** Speed increases, sudden jumps, NaN  
**Must be true:** Speed monotonically decreases (within tolerance)  

### A2: Max Speed Enforcement
**Scenario:** Apply multiple strong impulses  
**Real Haxball:** Ball speed never exceeds configured maxSpeed  
**Allowed:** Small overshoot (< 0.1 m/s) for one frame before clamping  
**Forbidden:** Sustained speed > maxSpeed  
**Must be true:** |velocity| <= maxSpeed + epsilon  

### A3: Wall Bounce - Perpendicular
**Scenario:** Ball approaches wall head-on with moderate speed  
**Real Haxball:** Ball bounces back with reduced speed, direction inverted  
**Allowed:** Small penetration (< 0.02m) for one frame during bounce  
**Forbidden:** Ball passing through wall, speed increase on bounce  
**Must be true:** Sign flip on normal component, |v_after| <= |v_before| * (wallBounce + 0.2)  

### A4: Wall Bounce - Diagonal
**Scenario:** Ball hits wall at 45° angle  
**Real Haxball:** Normal component inverted and reduced, tangent preserved (with friction)  
**Allowed:** Small tangent reduction due to wall friction  
**Forbidden:** Both components inverted, crazy angle changes  
**Must be true:** Tangent sign preserved, normal sign flipped  

### A5: Corner Bounce
**Scenario:** Ball hits corner region (e.g., top-right)  
**Real Haxball:** Both components bounce, no infinite velocity  
**Allowed:** Slight deviation from perfect physics due to sequential resolution  
**Forbidden:** Ball stuck in corner jitter, velocity explosion  
**Must be true:** |velocity| remains bounded, ball escapes corner within N frames  

---

## B. PLAYER + BALL (DRIBBLING / CONTACT)

### B1: No Magnetism - Idle Player Near Ball
**Scenario:** Player stationary just outside overlap distance  
**Real Haxball:** Ball doesn't move toward player  
**Allowed:** Numeric drift < 0.02m over 30 frames  
**Forbidden:** Ball accelerating toward player, distance decreasing  
**Must be true:** Distance stays >= sumR - epsilon, ball velocity toward player ? 0  

### B2: No Magnetism - Parallel Movement
**Scenario:** Player moves parallel to ball at safe distance (sumR + 0.1m)  
**Real Haxball:** Ball unaffected  
**Allowed:** Tiny drift perpendicular to motion  
**Forbidden:** Ball pulled sideways toward player  
**Must be true:** Distance remains stable, ball doesn't accelerate toward player  

### B3: Dribbling - Straight Line Push
**Scenario:** Player behind ball, pushing forward continuously  
**Real Haxball:** Ball stays ahead at contact distance, moves forward  
**Allowed:** Distance fluctuates within ±0.07m of sumR  
**Forbidden:** Ball moves backward, ball escapes far ahead, penetration > 0.03m  
**Must be true:** Ball.x >= Player.x consistently, distance ? sumR, vx > 0  

### B4: Dribbling - Diagonal Push
**Scenario:** Player pushes ball at 45° angle  
**Real Haxball:** Ball maintains diagonal direction, doesn't straighten  
**Allowed:** Angle deviation ±20° from ideal  
**Forbidden:** Ball motion becomes purely horizontal/vertical  
**Must be true:** Ball direction roughly aligned with push direction  

### B5: Release After Dribbling
**Scenario:** Player dribbles then stops/turns away  
**Real Haxball:** Ball detaches, continues with momentum, slows with friction  
**Allowed:** Small initial velocity transfer during detachment  
**Forbidden:** Ball sticks to player, ball velocity increases after release  
**Must be true:** Distance increases over time, speed decreases monotonically  

### B6: Close Control vs Non-Control
**Scenario:** Ball arrives from side, player barely touches it  
**Real Haxball:** Small deflection based on contact geometry  
**Allowed:** Some velocity transfer  
**Forbidden:** Ball auto-aligns to player's front, strong magnetism  
**Must be true:** Deflection angle reasonable (< 90°), no sudden jumps  

### B7: Overlapping Contact Resolution
**Scenario:** Player and ball overlap (degenerate case)  
**Real Haxball:** System resolves gracefully, pushes apart  
**Allowed:** 1-2 frames to separate  
**Forbidden:** NaN, infinite loop, ball stuck inside player  
**Must be true:** Distance increases to >= sumR within 5 frames, no NaN  

---

## C. PLAYER + BALL + WALL (WALL-PUSH, PINNING)

### C1: Continuous Push Into Wall (Pinning)
**Scenario:** Player behind ball, ball against right wall, player keeps pushing  
**Real Haxball:** Ball stays pinned near wall, doesn't bounce away, player remains behind  
**Allowed:** Small backoff (< 0.08m) from exact wall position  
**Forbidden:** Ball bounces strongly away, ball escapes far from wall, player penetrates ball  
**Must be true:** Ball.x ? wallX - backoff, player.x < ball.x, |vx| small  

### C2: Wall Sliding (Parallel to Wall)
**Scenario:** Ball pushed along wall (perpendicular to normal)  
**Real Haxball:** Ball slides along wall, doesn't escape into field  
**Allowed:** Small oscillation perpendicular to wall  
**Forbidden:** Ball drifts away from wall, ball stops moving parallel  
**Must be true:** Ball stays near wall (< 0.1m), moves in tangent direction  

### C3: Kick Toward Wall - Strong Bounce
**Scenario:** Ball kicked hard toward wall from distance  
**Real Haxball:** Ball hits wall, bounces back with reduced speed  
**Allowed:** Bounce reduction factor variance ±0.2  
**Forbidden:** Speed increase on bounce, ball passes through wall  
**Must be true:** |v_after| < |v_before|, sign flipped, ball position <= wallX  

### C4: Corner Push
**Scenario:** Player drives ball into corner (e.g., top-right)  
**Real Haxball:** Ball stays in corner, both wall constraints active  
**Allowed:** Small jitter during resolution  
**Forbidden:** Ball escapes through wall, velocity explosion  
**Must be true:** Ball.x <= right - radius, ball.y <= top - radius  

### C5: Wall Hold Duration
**Scenario:** Player pushes ball to wall, holds for N frames, then releases  
**Real Haxball:** Ball stays pinned while pushed, then bounces gently or rolls along wall  
**Allowed:** Small residual velocity after release  
**Forbidden:** Ball immediately bounces hard away when pressure stops  
**Must be true:** While pushing: pinned; After release: gentle separation  

---

## D. MULTI-PLAYER SCENARIOS

### D1: Two Players Near Ball - No Touch
**Scenario:** Two players circle ball outside overlap distance  
**Real Haxball:** Ball stays still (or moves with pre-existing velocity)  
**Allowed:** Numeric drift < 0.02m  
**Forbidden:** Ball pulled toward either player  
**Must be true:** Ball position and velocity stable  

### D2: Two Players Opposite Sides
**Scenario:** Player A left of ball, Player B right, both outside sumR  
**Real Haxball:** Ball doesn't accelerate unless contacted  
**Allowed:** Small drift if both very close  
**Forbidden:** Ball moves toward one side without contact  
**Must be true:** Net force ? 0, ball velocity stable  

### D3: Sequential Contacts (Passing Simulation)
**Scenario:** Player A dribbles, releases; after frames, Player B contacts  
**Real Haxball:** Smooth velocity changes, no teleport  
**Allowed:** Direction change based on contact geometry  
**Forbidden:** Sudden velocity jump inconsistent with contact  
**Must be true:** Velocity changes align with contact normals  

### D4: Contested Ball (Both Players Push)
**Scenario:** Two players on opposite sides both pushing  
**Real Haxball:** Ball moves in direction of net force  
**Allowed:** Complex resolution, small jitter  
**Forbidden:** Ball doesn't move, or flies away unrealistically  
**Must be true:** Resulting motion roughly in stronger player's direction  

---

## E. KICKS (WITH AND WITHOUT WALLS)

### E1: Close Kick - Open Field
**Scenario:** Player very close to ball (< sumR + 0.05m), presses kick  
**Real Haxball:** Ball gets strong impulse in player?ball direction  
**Allowed:** Speed variance ±20% of expected  
**Forbidden:** Wrong direction, too weak (< 50% expected), ball doesn't move  
**Must be true:** |v| >= kickImpulse/mass * 0.5, direction ? player?ball  

### E2: Kick at Angle
**Scenario:** Ball offset from player center line  
**Real Haxball:** Kick direction is player?ball vector, not player velocity  
**Allowed:** Small alignment with player velocity if implemented  
**Forbidden:** Kick perpendicular to player?ball  
**Must be true:** Kick direction dot player?ball > 0.85  

### E3: Kick + Wall Bounce
**Scenario:** Ball kicked toward wall, hits, bounces back  
**Real Haxball:** Speed reduced on bounce, direction inverted  
**Allowed:** Bounce factor variance  
**Forbidden:** Speed increase, wrong direction  
**Must be true:** Sign flip, magnitude reduction  

### E4: Kick Rate Limiting
**Scenario:** Spam kick button rapidly  
**Real Haxball:** Only one kick per cooldown period  
**Allowed:** Small timing variance  
**Forbidden:** Multiple kicks per frame  
**Must be true:** Time between kicks >= 1/kicksPerSecond - epsilon  

### E5: Kick Out of Range
**Scenario:** Player tries to kick ball beyond reach  
**Real Haxball:** No effect on ball  
**Allowed:** N/A  
**Forbidden:** Ball moves anyway  
**Must be true:** Ball velocity unchanged  

---

## F. EDGE CASES & STRESS TESTS

### F1: High Speed Ball
**Scenario:** Ball moving at near-maxSpeed  
**Real Haxball:** Speed clamped, wall bounces work, friction applies  
**Allowed:** One frame overshoot before clamping  
**Forbidden:** Speed increases beyond maxSpeed, wall penetration  
**Must be true:** Speed <= maxSpeed, physics stable  

### F2: Diagonal Dribbling Near Wall
**Scenario:** Player dribbles diagonally toward wall  
**Real Haxball:** Ball slides along wall after contact, doesn't escape  
**Allowed:** Some bounce-off before sliding  
**Forbidden:** Ball escapes through wall, excessive jitter  
**Must be true:** Ball.x <= wallX, motion continues in tangent direction  

### F3: Rapid Direction Changes
**Scenario:** Player zig-zags while dribbling  
**Real Haxball:** Ball follows roughly, some lag acceptable  
**Allowed:** Ball position lags behind player motion  
**Forbidden:** Ball teleports, ball doesn't follow at all  
**Must be true:** Ball general direction matches player path, forward progress made  

### F4: Zero Velocity States
**Scenario:** Ball and player both at rest, touching  
**Real Haxball:** No spontaneous movement  
**Allowed:** Numeric drift  
**Forbidden:** Sudden acceleration  
**Must be true:** Velocities remain near zero  

### F5: Same Position (Degenerate)
**Scenario:** Player and ball at exact same position  
**Real Haxball:** System synthesizes normal direction, separates  
**Allowed:** 1-2 frames to resolve  
**Forbidden:** NaN, crash, infinite loop  
**Must be true:** Separation occurs, no NaN  

### F6: Excessive Impulse (Beyond MaxSpeed)
**Scenario:** Apply kick or contact impulse that would exceed maxSpeed  
**Real Haxball:** Velocity clamped to maxSpeed  
**Allowed:** Direction preserved  
**Forbidden:** Velocity exceeds maxSpeed  
**Must be true:** |v| <= maxSpeed  

### F7: Corner Dribbling
**Scenario:** Player dribbles ball into corner and tries to continue  
**Real Haxball:** Ball stays in corner, both walls constrain  
**Allowed:** Small jitter, slight backoff from exact corner  
**Forbidden:** Ball escapes corner through wall  
**Must be true:** Ball.x <= right - radius, Ball.y <= top - radius  

### F8: Wall Bounce at Grazing Angle
**Scenario:** Ball barely touches wall (< 5° from parallel)  
**Real Haxball:** Tiny normal bounce, mostly tangent motion  
**Allowed:** Small normal component  
**Forbidden:** Large bounce away, wrong direction  
**Must be true:** Tangent component dominant, small normal  

---

## G. BASIC RULES (IF IMPLEMENTED)

### G1: Goal Detection
**Scenario:** Ball crosses goal line  
**Real Haxball:** Goal event triggered, positions recorded  
**Allowed:** 1-frame delay in detection  
**Forbidden:** Missed detection, double-counting  
**Must be true:** Event fires once per goal  

### G2: Ball Respawn After Goal
**Scenario:** Goal scored, ball respawns at center  
**Real Haxball:** Ball at (0, 0), velocity = 0  
**Allowed:** Small spawn offset if configured  
**Forbidden:** Ball spawns with velocity, wrong position  
**Must be true:** pos ? spawnPoint, vel ? 0  

### G3: Out of Bounds (if different from goal)
**Scenario:** Ball crosses side boundary  
**Real Haxball:** Ball respawns or returns to field  
**Allowed:** Implementation-specific  
**Forbidden:** Ball lost forever  
**Must be true:** Ball remains in valid play area or respawns  

---

## TEST IMPLEMENTATION GUIDELINES

### Assertion Types to Use:
1. **Inequalities:** `distance >= sumR - epsilon`
2. **Sign checks:** `velocity.x > 0` (moving right)
3. **Monotonic trends:** `speed[i+1] <= speed[i]` (friction)
4. **Direction alignment:** `dot(v, expected) > threshold`
5. **Bounded ranges:** `abs(distance - sumR) <= tolerance`

### Assertion Types to AVOID:
1. **Exact equality:** `distance == sumR` (too brittle)
2. **Frame-perfect timing:** Allow ±1-2 frame variance
3. **Perfect physics:** Real systems have numeric drift

### Tolerance Philosophy:
- **Penetration:** < 0.03m acceptable (visually negligible)
- **Distance to sumR:** ±0.07m acceptable during dribbling
- **Wall backoff:** < 0.08m acceptable for pinning
- **Angle deviation:** ±20° acceptable for diagonal motion
- **Speed variance:** ±20% acceptable for impulse application

### Test Naming Convention:
`{Category}_{Action}_{Expected}`

Examples:
- `NoMagnetism_IdlePlayerNearBall`
- `Dribble_StraightLine_BallStaysAhead`
- `WallPush_ContinuousRight_StaysPinned`
- `Kick_TowardWall_BouncesReduced`

---

## COVERAGE MATRIX

| Category | Scenarios | Priority |
|----------|-----------|----------|
| A. Ball Alone | 5 | High |
| B. Player + Ball | 7 | Critical |
| C. Wall Interactions | 5 | Critical |
| D. Multi-Player | 4 | Medium |
| E. Kicks | 5 | High |
| F. Edge Cases | 8 | High |
| G. Rules | 3 | Low (if implemented) |

**Total Scenarios:** ~37 distinct gameplay situations

---

## SUCCESS CRITERIA

Tests are GREEN when:
1. All assertions pass with documented tolerances
2. No NaN or infinity in any state variable
3. No console errors during execution
4. Ball behavior feels Haxball-like when visualized

Tests should FAIL when:
1. Magnetic attraction detected (ball pulled toward player without contact)
2. Ball escapes through walls
3. Physics becomes unstable (jitter, explosion)
4. Dribbling feels wrong (ball too far/near, wrong direction)
5. Wall pinning doesn't hold (strong bounce-back)

---

**Last Updated:** 2024
**Maintained by:** Development Team
**Reference Implementation:** HB_Ball.cs, HB_PlayerKick.cs
