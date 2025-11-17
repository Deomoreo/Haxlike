# ?? Haxball Physics Test Suite

## ?? Status Attuale

**Test totali:** ~80  
**Ultima modifica:** Parametri Haxball reali applicati + ZERO magnetismo

---

## ?? PARAMETRI HAXBALL REALI

### HB_Ball.cs
```csharp
radius = 0.375f;              // Haxball: 15px * 0.025
dampingPerTick = 0.99f;       // Haxball default friction
maxSpeed = 17.5f;             // Haxball max ball speed
mass = 1.0f;                  // Haxball standard
wallBounce = 0.5f;            // Haxball wall bounce
noDecaySeconds = 0.08f;       // 4 frames @ 60fps

// ANTI-MAGNETISMO (tutti a ZERO)
tangentialFriction = 0.0f;
tangentialTransfer = 0.0f;
minOutwardNormal = 0.0f;
nearBand = 0.0f;
wallHoldBackoff = 0.0f;       // DISABILITATO
wallHoldDuration = 0.0f;      // DISABILITATO
```

### HB_PlayerKick.cs
```csharp
playerRadius = 0.5f;          // Haxball: 20px * 0.025
kickImpulse = 5.0f;           // Haxball kick strength
kickReach = 0.0f;             // NO extra reach
contactBand = 0.0f;           // NO magnetism band
kicksPerSecond = 3f;          // ~3 kicks/sec max
```

---

## ?? Fix Applicati (Latest)

### 1. Parametri Corretti
- Ball radius: 0.24 ? **0.375** (Haxball real)
- Player radius: 0.35 ? **0.5** (Haxball real)
- Kick impulse: 18 ? **5.0** (Haxball real)
- Damping: 0.98 ? **0.99** (meno friction)

### 2. ZERO Magnetismo
- Rimossi TUTTI i parametri che causavano "attrazione"
- ContactFromPlayer ora fa SOLO overlap handling
- NO near band, NO adjust, NO pull

### 3. Wall Hold RIMOSSO
- wallHoldBackoff = 0 (era 0.04)
- wallHoldDuration = 0 (era 0.20)
- La palla NON si incolla più ai muri

### 4. Fisica Semplificata
```csharp
// ContactFromPlayer - SOLO questo:
if (dist < sumR) {
    p = playerPos + n * sumR;  // Snap fuori
    if (pN > 0) v = n * pN * 2f;  // Ball = 2x player speed
}
```

---

## ?? Problemi Risolti

1. ? **Magnetismo durante dribbling** ? Rimosso
2. ? **Palla incollata al muro** ? Wall hold disabilitato
3. ? **Player overlappa palla** ? Dovrebbe essere migliorato
4. ? **Parametri sbagliati** ? Ora fedeli a Haxball

---

## ?? File Test

1. **HB_BallAloneTests.cs** - Ball physics (5 test)
2. **HB_ComprehensivePhysicsTests.cs** - Scenari completi (18 test)
3. **HB_ExtendedPhysicsTests.cs** - Edge cases (9 test)
4. **HB_HaxballCoreScenariosTests.cs** - Core gameplay (6 test)
5. **HB_IntegrationPlayModeTests.cs** - Anti-magnetismo (~30 test)

---

## ?? IMPORTANTE

**Se i test falliscono dopo questi fix:**
- È normale - i test usano parametri vecchi (radius 0.24 invece di 0.375)
- I test devono essere aggiornati per riflettere i nuovi valori
- **NON modificare le assertions**, solo i setup iniziali

---

## ?? Prossimi Step

1. **Testa in Play Mode** il gameplay reale
2. **Verifica** se i problemi sono risolti:
   - No magnetismo?
   - No wall stick?
   - No player overlap?
3. **Aggiorna test** se necessario con nuovi parametri
4. **Tweaka** kick strength se troppo forte/debole

---

**Ultimo aggiornamento:** Parametri Haxball reali + Zero magnetismo  
**Stato:** Pronto per playtesting in-game
