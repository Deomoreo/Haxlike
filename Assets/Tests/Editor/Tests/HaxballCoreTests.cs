using UnityEngine;
using UnityEngine.TestTools;
using NUnit.Framework;
using System.Collections;
using System.Reflection;
using System.Linq;
using System;

// Tests adapted to avoid compile-time dependency on game classes by using reflection.
public class HB_PlayerKick_Tests
{
    private GameObject playerObj;
    private Component playerKick; // HB_PlayerKick via reflection
    private GameObject ballObj;
    private Component ball; // HB_Ball via reflection

    Type tPlayerKick;
    Type tBall;
    Type tNetworkIdentity;
    Type tNetworkServer;
    PropertyInfo networkServerActiveProp;

    [RuntimeInitializeOnLoadMethod]
    static void Init() {}

    void SetField(object obj, string name, object value)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) f.SetValue(obj, value);
        else
        {
            var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) p.SetValue(obj, value);
            else throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
        }
    }

    object GetField(object obj, string name)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) return f.GetValue(obj);
        var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (p != null) return p.GetValue(obj);
        throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
    }

    Type FindType(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType(name);
            if (t != null) return t;
            try
            {
                var byName = a.GetTypes().FirstOrDefault(x => x.Name == name);
                if (byName != null) return byName;
            }
            catch { }
        }
        return null;
    }

    [SetUp]
    public void Setup()
    {
        playerObj = new GameObject("Player");
        ballObj = new GameObject("Ball");

        tPlayerKick = FindType("HB_PlayerKick");
        tBall = FindType("HB_Ball");
        tNetworkIdentity = FindType("Mirror.NetworkIdentity");
        tNetworkServer = FindType("Mirror.NetworkServer");
        Assert.IsNotNull(tPlayerKick, "HB_PlayerKick type not found via reflection");
        Assert.IsNotNull(tBall, "HB_Ball type not found via reflection");
        Assert.IsNotNull(tNetworkIdentity, "Mirror.NetworkIdentity type not found via reflection");

        // Add NetworkIdentity to both objects before adding NetworkBehaviour
        playerObj.AddComponent(tNetworkIdentity);
        ballObj.AddComponent(tNetworkIdentity);

        // ensure Mirror thinks server is active for server-only methods
        if (tNetworkServer != null)
        {
            networkServerActiveProp = tNetworkServer.GetProperty("active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (networkServerActiveProp != null)
                networkServerActiveProp.SetValue(null, true);
        }

        playerKick = playerObj.AddComponent(tPlayerKick);
        ball = ballObj.AddComponent(tBall);

        // set references and fields via reflection
        SetField(playerKick, "ball", ball);
        SetField(playerKick, "playerRadius", 0.35f);
        SetField(ball, "radius", 0.24f);
        SetField(ball, "pos", Vector2.zero);
        SetField(ball, "vel", Vector2.zero);

        playerObj.transform.position = Vector2.left * 0.5f;
        ballObj.transform.position = Vector3.zero;
        playerObj.AddComponent<Rigidbody2D>();
    }

    [TearDown]
    public void Teardown()
    {
        // reset server active flag
        if (networkServerActiveProp != null)
            networkServerActiveProp.SetValue(null, false);

        UnityEngine.Object.DestroyImmediate(playerObj);
        UnityEngine.Object.DestroyImmediate(ballObj);
    }

    [Test]
    public void EnsureBallReference_AssignsBall()
    {
        // set to null then invoke EnsureBallReference
        SetField(playerKick, "ball", null);
        var method = playerKick.GetType().GetMethod("EnsureBallReference", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method, "EnsureBallReference method not found");
        method.Invoke(playerKick, null);
        var val = GetField(playerKick, "ball");
        Assert.IsNotNull(val);
    }

    [Test]
    public void TryKickServer_KickInRange_ImpulseApplied()
    {
        // configure
        SetField(playerKick, "kickImpulse", 10f);
        SetField(playerKick, "kickReach", 1f);
        SetField(playerKick, "useRateLimit", false);
        playerObj.transform.position = Vector2.zero;
        SetField(ball, "pos", Vector2.right * 0.5f);

        var method = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method, "TryKickServer method not found");
        method.Invoke(playerKick, null);

        var vel = (Vector2)GetField(ball, "vel");
        Assert.AreNotEqual(Vector2.zero, vel);
    }

    [Test]
    public void TryKickServer_KickOutOfRange_NoImpulse()
    {
        SetField(playerKick, "kickImpulse", 10f);
        SetField(playerKick, "kickReach", 0.01f);
        SetField(playerKick, "useRateLimit", false);
        playerObj.transform.position = Vector2.zero;
        SetField(ball, "pos", Vector2.right * 10f);

        var method = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method, "TryKickServer method not found");
        method.Invoke(playerKick, null);

        var vel = (Vector2)GetField(ball, "vel");
        Assert.AreEqual(Vector2.zero, vel);
    }

    [Test]
    public void CmdTryKick_HasCommandMethod()
    {
        var cmd = playerKick.GetType().GetMethod("CmdTryKick", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(cmd, "CmdTryKick method not found");
        var attrs = cmd.GetCustomAttributes(false);
        bool hasCommand = attrs.Any(a => a.GetType().Name == "CommandAttribute");
        Assert.IsTrue(hasCommand, "CmdTryKick should have CommandAttribute");
    }
}

public class HB_Ball_Tests
{
    private GameObject ballObj;
    private Component ball;
    Type tBall;
    Type tNetworkIdentity;
    Type tNetworkServer;
    PropertyInfo networkServerActiveProp;

    Type FindTypeLocal(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType(name);
            if (t != null) return t;
            try { var byName = a.GetTypes().FirstOrDefault(x => x.Name == name); if (byName != null) return byName; } catch { }
        }
        return null;
    }

    object GetField(object obj, string name)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) return f.GetValue(obj);
        var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (p != null) return p.GetValue(obj);
        throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
    }

    void SetField(object obj, string name, object value)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) f.SetValue(obj, value);
        else
        {
            var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) p.SetValue(obj, value);
            else throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
        }
    }

    [SetUp]
    public void Setup()
    {
        ballObj = new GameObject("Ball");
        tBall = FindTypeLocal("HB_Ball");
        tNetworkIdentity = FindTypeLocal("Mirror.NetworkIdentity");
        tNetworkServer = FindTypeLocal("Mirror.NetworkServer");
        Assert.IsNotNull(tBall, "HB_Ball type not found");
        Assert.IsNotNull(tNetworkIdentity, "Mirror.NetworkIdentity type not found");

        // add network identity
        ballObj.AddComponent(tNetworkIdentity);

        // ensure Mirror server active
        if (tNetworkServer != null)
        {
            networkServerActiveProp = tNetworkServer.GetProperty("active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (networkServerActiveProp != null)
                networkServerActiveProp.SetValue(null, true);
        }

        ball = ballObj.AddComponent(tBall);

        SetField(ball, "mass", 1f);
        SetField(ball, "radius", 0.24f);
        SetField(ball, "pos", Vector2.zero);
        SetField(ball, "vel", Vector2.zero);
    }

    [TearDown]
    public void Teardown()
    {
        // reset server active flag
        if (networkServerActiveProp != null)
            networkServerActiveProp.SetValue(null, false);

        UnityEngine.Object.DestroyImmediate(ballObj);
    }

    [Test]
    public void ApplyKick_ImpulseApplied()
    {
        var m = ball.GetType().GetMethod("ApplyKick", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(m, "ApplyKick not found");
        m.Invoke(ball, new object[] { Vector2.right, 10f });
        var vel = (Vector2)GetField(ball, "vel");
        Assert.AreNotEqual(Vector2.zero, vel);
    }

    [Test]
    public void ContactFromPlayer_Overlap_ChangesPositionOrVelocity()
    {
        var m = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(m, "ContactFromPlayer not found");
        SetField(ball, "pos", Vector2.zero);
        SetField(ball, "vel", Vector2.zero);
        m.Invoke(ball, new object[] { Vector2.zero, Vector2.right * 2f, 0.5f });
        var vel = (Vector2)GetField(ball, "vel");
        var pos = (Vector2)GetField(ball, "pos");
        Assert.IsTrue(vel != Vector2.zero || pos != Vector2.zero);
    }

    [Test]
    public void SetBoundsFromRects_AssignsBounds()
    {
        var m = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(m, "SetBoundsFromRects not found");
        Rect r = new Rect(-1, -2, 2, 4);
        m.Invoke(ball, new object[] { r });
        Assert.AreEqual(-1f, (float)GetField(ball, "left"));
        Assert.AreEqual(1f, (float)GetField(ball, "right"));
        Assert.AreEqual(-2f, (float)GetField(ball, "bottom"));
        Assert.AreEqual(2f, (float)GetField(ball, "top"));
    }

    [Test]
    public void CaptureNextPush_SetsCount()
    {
        var m = ball.GetType().GetMethod("CaptureNextPush", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(m, "CaptureNextPush not found");
        m.Invoke(ball, new object[] { 3 });
        Assert.AreEqual(3, (int)GetField(ball, "capturePushCount"));
    }
}

public class SetupHaxballProject_Tests
{
    Type FindType(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType(name);
            if (t != null) return t;
            try { var byName = a.GetTypes().FirstOrDefault(x => x.Name == name); if (byName != null) return byName; } catch { }
        }
        return null;
    }

    [Test]
    public void CreateRequiredLayers_DoesNotThrow()
    {
#if UNITY_EDITOR
        var t = FindType("SetupHaxballProject");
        Assert.IsNotNull(t, "SetupHaxballProject type not found");
        var m = t.GetMethod("CreateRequiredLayers", BindingFlags.Public | BindingFlags.Static);
        Assert.IsNotNull(m, "CreateRequiredLayers not found");
        m.Invoke(null, null);
#endif
    }

    [Test]
    public void ApplyLayerCollisionMatrix_DoesNotThrow()
    {
#if UNITY_EDITOR
        var t = FindType("SetupHaxballProject");
        Assert.IsNotNull(t, "SetupHaxballProject type not found");
        var m = t.GetMethod("ApplyLayerCollisionMatrix", BindingFlags.Public | BindingFlags.Static);
        Assert.IsNotNull(m, "ApplyLayerCollisionMatrix not found");
        m.Invoke(null, null);
#endif
    }

    [Test]
    public void ValidateSetupMenu_DoesNotThrow()
    {
#if UNITY_EDITOR
        var t = FindType("SetupHaxballProject");
        Assert.IsNotNull(t, "SetupHaxballProject type not found");
        var m = t.GetMethod("ValidateSetupMenu", BindingFlags.Public | BindingFlags.Static);
        Assert.IsNotNull(m, "ValidateSetupMenu not found");
        m.Invoke(null, null);
#endif
    }
}

public class FieldBorders_Tests
{
    private GameObject go;
    private Component borders;
    private SpriteRenderer sr;
    Type tFieldBorders;

    Type FindType(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType(name);
            if (t != null) return t;
            try { var byName = a.GetTypes().FirstOrDefault(x => x.Name == name); if (byName != null) return byName; } catch { }
        }
        return null;
    }

    [SetUp]
    public void Setup()
    {
        go = new GameObject("FieldBorders");
        tFieldBorders = FindType("FieldBorders");
        Assert.IsNotNull(tFieldBorders, "FieldBorders type not found");
        borders = go.AddComponent(tFieldBorders);

        var srObj = new GameObject("SpriteRenderer");
        sr = srObj.AddComponent<SpriteRenderer>();
        // set sprite
        var tex = new Texture2D(16, 16);
        sr.sprite = Sprite.Create(tex, new Rect(0,0,16,16), Vector2.one * 0.5f);
        // set via reflection
        var f = borders.GetType().GetField("fieldSprite", BindingFlags.Public | BindingFlags.Instance);
        if (f != null) f.SetValue(borders, sr);
    }

    [TearDown]
    public void Teardown()
    {
        UnityEngine.Object.DestroyImmediate(go);
        UnityEngine.Object.DestroyImmediate(sr.gameObject);
    }

    [Test]
    public void ComputeRects_DoesNotThrow()
    {
        var method = borders.GetType().GetMethod("ComputeRects", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(method, "ComputeRects method not found");
        method.Invoke(borders, null);
    }

    [Test]
    public void BuildDualWalls_DoesNotThrow()
    {
        // create simple prefabs as GameObjects
        var wallBall = new GameObject("WallBall");
        var wallPlayer = new GameObject("WallPlayer");
        var fBall = borders.GetType().GetField("wallPrefabBall", BindingFlags.Public | BindingFlags.Instance);
        var fPlayer = borders.GetType().GetField("wallPrefabPlayer", BindingFlags.Public | BindingFlags.Instance);
        if (fBall != null) fBall.SetValue(borders, wallBall);
        if (fPlayer != null) fPlayer.SetValue(borders, wallPlayer);

        var m = borders.GetType().GetMethod("BuildDualWalls", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(m, "BuildDualWalls not found");
        m.Invoke(borders, null);

        UnityEngine.Object.DestroyImmediate(wallBall);
        UnityEngine.Object.DestroyImmediate(wallPlayer);
    }

    [Test]
    public void BuildDualWalls_BuildsTwoRootsWithFourWallsEach()
    {
        var wallBall = new GameObject("WallBall");
        var wallPlayer = new GameObject("WallPlayer");
        var fBall = borders.GetType().GetField("wallPrefabBall", BindingFlags.Public | BindingFlags.Instance);
        var fPlayer = borders.GetType().GetField("wallPrefabPlayer", BindingFlags.Public | BindingFlags.Instance);
        if (fBall != null) fBall.SetValue(borders, wallBall);
        if (fPlayer != null) fPlayer.SetValue(borders, wallPlayer);

        var m = borders.GetType().GetMethod("BuildDualWalls", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(m, "BuildDualWalls not found");
        m.Invoke(borders, null);

        // two roots
        Assert.AreEqual(2, go.transform.childCount);
        foreach (Transform child in go.transform)
            Assert.AreEqual(4, child.childCount);

        UnityEngine.Object.DestroyImmediate(wallBall);
        UnityEngine.Object.DestroyImmediate(wallPlayer);
    }
}

// ============== ADVANCED BALL PHYSICS TESTS ==============
public class HB_Ball_AdvancedPhysics_Tests
{
    private GameObject ballObj;
    private Component ball;
    private Type tBall;
    private Type tNetworkIdentity;
    private Type tNetworkServer;
    private PropertyInfo networkServerActiveProp;

    Type FindTypeLocal(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType(name);
            if (t != null) return t;
            try { var byName = a.GetTypes().FirstOrDefault(x => x.Name == name); if (byName != null) return byName; } catch { }
        }
        return null;
    }

    object GetField(object obj, string name)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) return f.GetValue(obj);
        var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (p != null) return p.GetValue(obj);
        throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
    }

    void SetField(object obj, string name, object value)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) f.SetValue(obj, value);
        else
        {
            var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) p.SetValue(obj, value);
            else throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
        }
    }

    [SetUp]
    public void Setup()
    {
        ballObj = new GameObject("BallAdvanced");
        tBall = FindTypeLocal("HB_Ball");
        tNetworkIdentity = FindTypeLocal("Mirror.NetworkIdentity");
        tNetworkServer = FindTypeLocal("Mirror.NetworkServer");
        Assert.IsNotNull(tBall, "HB_Ball type not found");
        Assert.IsNotNull(tNetworkIdentity, "Mirror.NetworkIdentity type not found");

        ballObj.AddComponent(tNetworkIdentity);

        if (tNetworkServer != null)
        {
            networkServerActiveProp = tNetworkServer.GetProperty("active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (networkServerActiveProp != null)
                networkServerActiveProp.SetValue(null, true);
        }

        ball = ballObj.AddComponent(tBall);
        SetField(ball, "mass", 1f);
        SetField(ball, "radius", 0.24f);
        SetField(ball, "pos", Vector2.zero);
        SetField(ball, "vel", Vector2.zero);
        // shrink bounds near origin for quicker collisions
        var setBounds = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(setBounds);
        setBounds.Invoke(ball, new object[] { new Rect(-2f, -1f, 4f, 2f) });
    }

    [TearDown]
    public void Teardown()
    {
        if (networkServerActiveProp != null)
            networkServerActiveProp.SetValue(null, false);
        UnityEngine.Object.DestroyImmediate(ballObj);
    }

    [Test]
    public void FixedUpdate_RightWallBounce_FlipsXVelocity()
    {
        // place near right, moving right
        float right = (float)GetField(ball, "right");
        float radius = (float)GetField(ball, "radius");
        SetField(ball, "pos", new Vector2(right - radius - 0.01f, 0f));
        SetField(ball, "vel", new Vector2(5f, 0f));
        var fixedUpdate = ball.GetType().GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(fixedUpdate);
        fixedUpdate.Invoke(ball, null);
        Vector2 vel = (Vector2)GetField(ball, "vel");
        Assert.Less(vel.x, 0f); // bounced to the left
    }

    [Test]
    public void ContactNearBand_NoChangeWithoutOverlap()
    {
        float radius = (float)GetField(ball, "radius");
        float near = (float)GetField(ball, "nearBand");
        Vector2 p0 = (Vector2)GetField(ball, "pos");
        Vector2 v0 = (Vector2)GetField(ball, "vel");
        var contact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(contact);
        float playerR = 0.5f;
        float sumR = playerR + radius;
        Vector2 playerPos = Vector2.right * (sumR + near * 0.5f);
        Vector2 playerVel = Vector2.left * 2f;
        contact.Invoke(ball, new object[] { playerPos, playerVel, playerR });
        Vector2 p1 = (Vector2)GetField(ball, "pos");
        Vector2 v1 = (Vector2)GetField(ball, "vel");
        Assert.AreEqual(p0, p1);
        Assert.AreEqual(v0, v1);
    }

    [Test]
    public void ContactOverlap_StrongPush_AddsOutwardVelocity()
    {
        float radius = (float)GetField(ball, "radius");
        var contact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(contact);
        float playerR = 0.5f;
        Vector2 playerPos = new Vector2(-0.2f, 0f);
        SetField(ball, "pos", playerPos + Vector2.right * 0.5f); // overlap
        SetField(ball, "vel", Vector2.zero);
        float pushThreshold = (float)GetField(ball, "pushThreshold");
        Vector2 playerVel = Vector2.right * (pushThreshold + 0.5f);
        contact.Invoke(ball, new object[] { playerPos, playerVel, playerR });
        Vector2 v = (Vector2)GetField(ball, "vel");
        Assert.Greater(v.x, 0.1f);
    }

    [Test]
    public void ContactOverlap_ZeroDistance_Resolved()
    {
        var contact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
        Assert.IsNotNull(contact);
        float playerR = 0.5f;
        Vector2 playerPos = Vector2.zero;
        SetField(ball, "pos", playerPos); // exact overlap
        SetField(ball, "vel", Vector2.zero);
        contact.Invoke(ball, new object[] { playerPos, Vector2.up * 2f, playerR });
        Vector2 p = (Vector2)GetField(ball, "pos");
        Assert.AreNotEqual(playerPos, p);
    }
}

public class HB_PlayerKick_RateLimit_Tests
{
    private GameObject playerObj;
    private Component playerKick;
    private GameObject ballObj;
    private Component ball;
    Type tPlayerKick,tBall,tNI,tNS; PropertyInfo pActive;

    Type FindTypeLocal(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType(name);
            if (t != null) return t;
            try { var byName = a.GetTypes().FirstOrDefault(x => x.Name == name); if (byName != null) return byName; } catch { }
        }
        return null;
    }
    void SetField(object obj, string name, object value)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        if (f!=null) { f.SetValue(obj,value); return; }
        var p = obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        if (p!=null) { p.SetValue(obj,value,null); return; }
        throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
    }
    T GetField<T>(object obj, string name)
    {
        var f = obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        if (f!=null) return (T)f.GetValue(obj);
        var p = obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        if (p!=null) return (T)p.GetValue(obj,null);
        throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
    }

    [SetUp]
    public void Setup()
    {
        playerObj = new GameObject("PlayerRate");
        ballObj = new GameObject("BallRate");
        tPlayerKick = FindTypeLocal("HB_PlayerKick");
        tBall = FindTypeLocal("HB_Ball");
        tNI = FindTypeLocal("Mirror.NetworkIdentity");
        tNS = FindTypeLocal("Mirror.NetworkServer");
        Assert.IsNotNull(tPlayerKick); Assert.IsNotNull(tBall); Assert.IsNotNull(tNI);
        playerObj.AddComponent(tNI); ballObj.AddComponent(tNI);
        if (tNS!=null)
        {
            pActive = tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
            pActive?.SetValue(null,true,null);
        }
        playerKick = playerObj.AddComponent(tPlayerKick);
        ball = ballObj.AddComponent(tBall);
        SetField(playerKick, "ball", ball);
        SetField(ball, "pos", Vector2.zero);
        SetField(ball, "vel", Vector2.zero);
        SetField(ball, "radius", 0.24f);
        SetField(playerKick, "playerRadius", 0.35f);
        playerObj.AddComponent<Rigidbody2D>();
        playerObj.transform.position = Vector2.zero;
        SetField(playerKick, "kickImpulse", 5f);
        SetField(playerKick, "kickReach", 1f);
        SetField(playerKick, "useRateLimit", true);
        SetField(playerKick, "kicksPerSecond", 5f);
    }

    [TearDown]
    public void Teardown()
    {
        pActive?.SetValue(null,false,null);
        UnityEngine.Object.DestroyImmediate(playerObj);
        UnityEngine.Object.DestroyImmediate(ballObj);
    }

    [Test]
    public void TryKickServer_RateLimit_BlocksSecondThenAllowsAfterReset()
    {
        var tryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic|BindingFlags.Instance);
        Assert.IsNotNull(tryKick);
        // place ball in range
        SetField(ball, "pos", Vector2.right*0.5f);
        // first kick
        tryKick.Invoke(playerKick,null);
        Vector2 v1 = GetField<Vector2>(ball, "vel");
        // immediate second attempt should be blocked by rate limit
        tryKick.Invoke(playerKick,null);
        Vector2 v2 = GetField<Vector2>(ball, "vel");
        Assert.AreEqual(v1, v2, "Second kick should be blocked by rate limit");
        // force reset rate limiter
        var nextKickField = playerKick.GetType().GetField("nextKickTimeServer", BindingFlags.NonPublic|BindingFlags.Instance);
        Assert.IsNotNull(nextKickField);
        nextKickField.SetValue(playerKick, -1.0);
        tryKick.Invoke(playerKick,null);
        Vector2 v3 = GetField<Vector2>(ball, "vel");
        Assert.Greater(v3.magnitude, v2.magnitude, "Kick should apply again after resetting limiter");
    }
}

public class HB_Ball_MorePhysics_Tests
{
    GameObject ballObj; Component ball; Type tBall,tNI,tNS; PropertyInfo pActive;

    Type FindTypeLocal(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
    { var t = a.GetType(name); if (t!=null) return t; try{ var bn=a.GetTypes().FirstOrDefault(x=>x.Name==name); if (bn!=null) return bn; } catch {} }
        return null;
    }
    void SetField(object obj,string name,object value)
    { var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null){f.SetValue(obj,value);return;} var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null){p.SetValue(obj,value,null);return;} throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}"); }
    T GetField<T>(object obj,string name)
    { var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null) return (T)f.GetValue(obj); var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null) return (T)p.GetValue(obj,null); throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}"); }

    [SetUp]
    public void Setup()
    {
        tBall = FindTypeLocal("HB_Ball");
        tNI = FindTypeLocal("Mirror.NetworkIdentity");
        tNS = FindTypeLocal("Mirror.NetworkServer");
        Assert.IsNotNull(tBall); Assert.IsNotNull(tNI);
        ballObj = new GameObject("BallMore"); ballObj.AddComponent(tNI);
        if (tNS!=null) { pActive = tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); pActive?.SetValue(null,true,null);}        
        ball = ballObj.AddComponent(tBall);
        SetField(ball, "mass", 1f);
        SetField(ball, "radius", 0.24f);
        SetField(ball, "pos", Vector2.zero);
        SetField(ball, "vel", Vector2.zero);
        // bounds tight around origin
        var setBounds = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public|BindingFlags.Instance);
        setBounds.Invoke(ball, new object[]{ new Rect(-1.5f,-1f,3f,2f)});
    }

    [TearDown]
    public void Teardown()
    {
        pActive?.SetValue(null,false,null);
        UnityEngine.Object.DestroyImmediate(ballObj);
    }

    [Test]
    public void LeftWall_Gentle_NoBounce()
    {
        // move left slowly into the left wall so |vN| <= gentleNormalSpeed
        float left = GetField<float>(ball, "left");
        float radius = GetField<float>(ball, "radius");
        SetField(ball, "pos", new Vector2(left + radius + 0.01f, 0));
        // choose speed slightly below gentleNormalSpeed
        float gentle = GetField<float>(ball, "gentleNormalSpeed");
        SetField(ball, "vel", new Vector2(-(gentle*0.5f), 0));
        var fixedUpdate = ball.GetType().GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance);
        fixedUpdate.Invoke(ball, null);
        Vector2 vel = GetField<Vector2>(ball, "vel");
        Assert.GreaterOrEqual(vel.x, 0f, "Normal component should not bounce inward after gentle collision");
    }

    [Test]
    public void MaxSpeedClamp_AfterHugeKick()
    {
        var applyKick = ball.GetType().GetMethod("ApplyKick", BindingFlags.Public|BindingFlags.Instance);
        Assert.IsNotNull(applyKick);
        float maxSpeed = GetField<float>(ball, "maxSpeed");
        applyKick.Invoke(ball, new object[]{ Vector2.right, 999f });
        Vector2 v = GetField<Vector2>(ball, "vel");
        Assert.LessOrEqual(v.magnitude, maxSpeed + 1e-3f);
    }

    [Test]
    public void TangentialAccompaniment_InOverlap_AddsTangentialVelocity()
    {
        var contact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public|BindingFlags.Instance);
        float playerR = 0.5f; float radius = GetField<float>(ball, "radius");
        Vector2 playerPos = new Vector2(0,0);
        // overlap exactly on the left side
        SetField(ball, "pos", playerPos + Vector2.right * (playerR + radius - 0.01f));
        SetField(ball, "vel", Vector2.zero);
        // pure tangential player motion (upwards), small magnitude
        contact.Invoke(ball, new object[]{ playerPos, Vector2.up * 2f, playerR });
        Vector2 v = GetField<Vector2>(ball, "vel");
        Assert.AreNotEqual(0f, v.y, "Expected some tangential velocity from accompaniment");
    }

    [Test]
    public void PushCooldown_BlocksImmediateSecondImpulse()
    {
        var contact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public|BindingFlags.Instance);
        float playerR = 0.5f; float radius = GetField<float>(ball, "radius");
        Vector2 playerPos = new Vector2(-0.4f,0);
        SetField(ball, "pos", playerPos + Vector2.right * (playerR+radius-0.02f));
        SetField(ball, "vel", Vector2.zero);
        // strong push
        float pushThr = GetField<float>(ball, "pushThreshold");
        Vector2 pVel = Vector2.right * (pushThr + 1f);
        contact.Invoke(ball, new object[]{ playerPos, pVel, playerR });
        Vector2 v1 = GetField<Vector2>(ball, "vel");
        // immediate second call should be throttled
        contact.Invoke(ball, new object[]{ playerPos, pVel, playerR });
        Vector2 v2 = GetField<Vector2>(ball, "vel");
        Assert.LessOrEqual(v2.x, v1.x + 1e-3f, "Second push should be ignored by cooldown");
    }
}

// ================== EVEN DEEPER PHYSICS TESTS ==================
public class HB_Ball_NoDecay_And_Damping_Tests
{
    private GameObject ballObj; private Component ball; private Type tBall,tNI,tNS; private PropertyInfo pActive;

    Type Find(string name){foreach(var a in AppDomain.CurrentDomain.GetAssemblies()){var t=a.GetType(name); if(t!=null)return t; try{var bn=a.GetTypes().FirstOrDefault(x=>x.Name==name); if(bn!=null)return bn;}catch{}} return null;}
    void SetField(object obj,string name,object value){var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null){f.SetValue(obj,value); return;} var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null){p.SetValue(obj,value,null); return;} throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");}
    T GetField<T>(object obj,string name){var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null) return (T)f.GetValue(obj); var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null) return (T)p.GetValue(obj,null); throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");}

    [SetUp]
    public void Setup(){tBall=Find("HB_Ball"); tNI=Find("Mirror.NetworkIdentity"); tNS=Find("Mirror.NetworkServer"); Assert.IsNotNull(tBall); Assert.IsNotNull(tNI); ballObj=new GameObject("BallDecay"); ballObj.AddComponent(tNI); if(tNS!=null){pActive=tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); pActive?.SetValue(null,true,null);} ball=ballObj.AddComponent(tBall); SetField(ball,"mass",1f); SetField(ball,"radius",0.24f); SetField(ball,"pos",Vector2.zero); SetField(ball,"vel",Vector2.zero); var setBounds=ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public|BindingFlags.Instance); setBounds.Invoke(ball,new object[]{new Rect(-2,-1,4,2)});}    
    [TearDown]
    public void Teardown(){pActive?.SetValue(null,false,null); UnityEngine.Object.DestroyImmediate(ballObj);}    

    [Test]
    public void NoDecayUntilFuture_NoDampingOverManyTicks(){SetField(ball,"vel",new Vector2(3f,0f)); // set long noDecay
        var fNo=ball.GetType().GetField("noDecayUntil", BindingFlags.NonPublic|BindingFlags.Instance); Assert.IsNotNull(fNo); fNo.SetValue(ball, 999f);
        var mi=ball.GetType().GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance);
        Vector2 v0=GetField<Vector2>(ball,"vel"); for(int i=0;i<50;i++) mi.Invoke(ball,null); Vector2 v1=GetField<Vector2>(ball,"vel");
        Assert.AreEqual(v0, v1, "Velocity should be unchanged while noDecay is in the future"); }

    [Test]
    public void AfterNoDecay_DampingReducesSpeed(){SetField(ball,"vel",new Vector2(3f,0f)); var fNo=ball.GetType().GetField("noDecayUntil", BindingFlags.NonPublic|BindingFlags.Instance); fNo.SetValue(ball, -1f); var mi=ball.GetType().GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance); float m0=GetField<Vector2>(ball,"vel").magnitude; for(int i=0;i<10;i++) mi.Invoke(ball,null); float m1=GetField<Vector2>(ball,"vel").magnitude; Assert.Less(m1, m0, "Velocity should decay after noDecay"); }
}

public class HB_Ball_WallCorner_Tests
{
    GameObject ballObj; Component ball; Type tBall,tNI,tNS; PropertyInfo pActive;
    Type Find(string name){foreach(var a in AppDomain.CurrentDomain.GetAssemblies()){var t=a.GetType(name); if(t!=null)return t; try{var bn=a.GetTypes().FirstOrDefault(x=>x.Name==name); if(bn!=null)return bn;}catch{}} return null;}
    void SetField(object obj,string name,object value){var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null){f.SetValue(obj,value);return;} var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null){p.SetValue(obj,value,null);return;} throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");}
    T GetField<T>(object obj,string name){var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null) return (T)f.GetValue(obj); var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null) return (T)p.GetValue(obj,null); throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");}

    [SetUp] public void Setup(){tBall=Find("HB_Ball"); tNI=Find("Mirror.NetworkIdentity"); tNS=Find("Mirror.NetworkServer"); Assert.IsNotNull(tBall); Assert.IsNotNull(tNI); ballObj=new GameObject("BallCorner"); ballObj.AddComponent(tNI); if(tNS!=null){pActive=tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); pActive?.SetValue(null,true,null);} ball=ballObj.AddComponent(tBall); SetField(ball,"mass",1f); SetField(ball,"radius",0.24f); SetField(ball,"pos",Vector2.zero); SetField(ball,"vel",Vector2.zero); var setBounds=ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public|BindingFlags.Instance); setBounds.Invoke(ball,new object[]{new Rect(-1,-1,2,2)});}    
    [TearDown] public void Teardown(){pActive?.SetValue(null,false,null); UnityEngine.Object.DestroyImmediate(ballObj);}    

    [Test]
    public void StuckAtWall_NudgesAlongTangent(){ float left=GetField<float>(ball,"left"); float radius=GetField<float>(ball,"radius"); SetField(ball,"pos", new Vector2(left+radius, 0)); SetField(ball,"vel", Vector2.zero); var mi=ball.GetType().GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance); mi.Invoke(ball,null); Vector2 v=GetField<Vector2>(ball,"vel"); Assert.Greater(v.magnitude, 0.05f, "Expected small slide nudge along tangent"); }

    [Test]
    public void CornerClamp_NoPenetration(){ float right=GetField<float>(ball,"right"); float top=GetField<float>(ball,"top"); float radius=GetField<float>(ball,"radius"); SetField(ball,"pos", new Vector2(right+0.2f, top+0.2f)); SetField(ball,"vel", new Vector2(1,1)); var mi=ball.GetType().GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance); mi.Invoke(ball,null); Vector2 p=GetField<Vector2>(ball,"pos"); Assert.LessOrEqual(p.x, right - radius + 1e-4f); Assert.LessOrEqual(p.y, top - radius + 1e-4f); }
}

public class HB_PlayerKick_KickDirection_Tests
{
    GameObject playerObj, ballObj; Component playerKick, ball; Type tPK,tBall,tNI,tNS; PropertyInfo pActive;
    Type Find(string name){foreach(var a in AppDomain.CurrentDomain.GetAssemblies()){var t=a.GetType(name); if(t!=null)return t; try{var bn=a.GetTypes().FirstOrDefault(x=>x.Name==name); if(bn!=null)return bn;}catch{}} return null;}
    void SetField(object obj,string name,object value){var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null){f.SetValue(obj,value);return;} var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null){p.SetValue(obj,value,null);return;} throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");}
    T GetField<T>(object obj,string name){var f=obj.GetType().GetField(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null) return (T)f.GetValue(obj); var p=obj.GetType().GetProperty(name, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null) return (T)p.GetValue(obj,null); throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");}

    [SetUp]
    public void Setup(){ playerObj=new GameObject("PKDir_Player"); ballObj=new GameObject("PKDir_Ball"); tPK=Find("HB_PlayerKick"); tBall=Find("HB_Ball"); tNI=Find("Mirror.NetworkIdentity"); tNS=Find("Mirror.NetworkServer"); Assert.IsNotNull(tPK); Assert.IsNotNull(tBall); Assert.IsNotNull(tNI); playerObj.AddComponent(tNI); ballObj.AddComponent(tNI); if(tNS!=null){pActive=tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); pActive?.SetValue(null,true,null);} playerKick=playerObj.AddComponent(tPK); ball=ballObj.AddComponent(tBall); SetField(playerKick,"ball",ball); SetField(playerKick,"playerRadius",0.35f); SetField(playerKick,"kickImpulse",10f); SetField(playerKick,"kickReach",1f); SetField(playerKick,"useRateLimit",false); SetField(ball,"radius",0.24f); SetField(ball,"pos", Vector2.right*0.6f); SetField(ball,"vel", Vector2.zero); playerObj.transform.position=Vector2.zero; playerObj.AddComponent<Rigidbody2D>(); }
    [TearDown]
    public void Teardown(){ pActive?.SetValue(null,false,null); UnityEngine.Object.DestroyImmediate(playerObj); UnityEngine.Object.DestroyImmediate(ballObj);}    

    [Test]
    public void KickDirection_IsOutwardFromPlayer(){ var mi=playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic|BindingFlags.Instance); mi.Invoke(playerKick,null); Vector2 v=GetField<Vector2>(ball,"vel"); Vector2 n=GetField<Vector2>(ball,"pos") - (Vector2)playerObj.transform.position; if(n.sqrMagnitude>1e-6f) n.Normalize(); Assert.Greater(Vector2.Dot(v,n), 0.01f, "Kick should push ball outward along player?ball normal"); }
}

// ============== EXTRA ADVANCED EDITOR TESTS ==============
public class HB_Ball_Determinism_Tests
{
    GameObject aObj,bObj; Component a,b; Type tBall,tNI,tNS; System.Reflection.PropertyInfo pActive;
    Type Find(string name){foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()){var t=asm.GetType(name); if(t!=null) return t; try{var bn=asm.GetTypes().FirstOrDefault(x=>x.Name==name); if(bn!=null) return bn;}catch{}} return null;}
    void SetField(object o,string n,object v){var f=o.GetType().GetField(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null){f.SetValue(o,v);return;} var p=o.GetType().GetProperty(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null){p.SetValue(o,v,null);return;} throw new Exception($"Field/Property '{n}' not found on {o.GetType().Name}");}
    T GetField<T>(object o,string n){var f=o.GetType().GetField(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null) return (T)f.GetValue(o); var p=o.GetType().GetProperty(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null) return (T)p.GetValue(o,null); throw new Exception($"Field/Property '{n}' not found on {o.GetType().Name}");}

    [SetUp] public void Setup(){ tBall=Find("HB_Ball"); tNI=Find("Mirror.NetworkIdentity"); tNS=Find("Mirror.NetworkServer"); Assert.IsNotNull(tBall); Assert.IsNotNull(tNI); aObj=new GameObject("BallA"); bObj=new GameObject("BallB"); aObj.AddComponent(tNI); bObj.AddComponent(tNI); if(tNS!=null){pActive=tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); pActive?.SetValue(null,true,null);} a=aObj.AddComponent(tBall); b=bObj.AddComponent(tBall);
        foreach(var ball in new[]{a,b}){ SetField(ball,"mass",1f); SetField(ball,"radius",0.24f); SetField(ball,"pos", Vector2.zero); SetField(ball,"vel", new Vector2(2f, 0.5f)); var setBounds=ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public|BindingFlags.Instance); setBounds.Invoke(ball, new object[]{ new Rect(-2f,-1.2f,4f,2.4f)});} }
    [TearDown] public void Teardown(){ pActive?.SetValue(null,false,null); UnityEngine.Object.DestroyImmediate(aObj); UnityEngine.Object.DestroyImmediate(bObj);}    

    [Test]
    public void DeterministicSequence_RepeatedRuns_IdenticalState()
    {
        // drive both balls with the same scripted contact events and FixedUpdate steps
        var fixedUpdate = tBall.GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance);
        var contact = tBall.GetMethod("ContactFromPlayer", BindingFlags.Public|BindingFlags.Instance);
        Assert.IsNotNull(fixedUpdate); Assert.IsNotNull(contact);
        // scripted inputs: player at left moving right then up
        Vector2 playerPos = new Vector2(-0.6f, 0f); float playerR = 0.5f; Vector2 pVel1 = new Vector2(2.2f, 0f); Vector2 pVel2 = new Vector2(0f, 2.0f);
        // simulate 40 physics steps with contact at specific frames
        for(int i=0;i<40;i++)
        {
            if (i==5 || i==6 || i==7) { contact.Invoke(a, new object[]{ playerPos, pVel1, playerR}); contact.Invoke(b, new object[]{ playerPos, pVel1, playerR}); }
            if (i==15 || i==16) { contact.Invoke(a, new object[]{ playerPos, pVel2, playerR}); contact.Invoke(b, new object[]{ playerPos, pVel2, playerR}); }
            fixedUpdate.Invoke(a,null); fixedUpdate.Invoke(b,null);
        }
        Vector2 aPos = GetField<Vector2>(a,"pos"); Vector2 aVel = GetField<Vector2>(a,"vel");
        Vector2 bPos = GetField<Vector2>(b,"pos"); Vector2 bVel = GetField<Vector2>(b,"vel");
        Assert.AreEqual(aPos, bPos, "Positions should match across identical runs");
        Assert.AreEqual(aVel, bVel, "Velocities should match across identical runs");
    }
}

public class HB_Ball_TransformSync_Tests
{
    GameObject ballObj; Component ball; Type tBall,tNI,tNS; System.Reflection.PropertyInfo pActive;
    Type Find(string name){foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()){var t=asm.GetType(name); if(t!=null) return t; try{var bn=asm.GetTypes().FirstOrDefault(x=>x.Name==name); if(bn!=null) return bn;}catch{}} return null;}
    void SetField(object o,string n,object v){var f=o.GetType().GetField(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null){f.SetValue(o,v);return;} var p=o.GetType().GetProperty(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null){p.SetValue(o,v,null);return;} throw new Exception($"Field/Property '{n}' not found on {o.GetType().Name}");}
    T GetField<T>(object o,string n){var f=o.GetType().GetField(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null) return (T)f.GetValue(o); var p=o.GetType().GetProperty(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null) return (T)p.GetValue(o,null); throw new Exception($"Field/Property '{n}' not found on {o.GetType().Name}");}

    [SetUp] public void Setup(){ tBall=Find("HB_Ball"); tNI=Find("Mirror.NetworkIdentity"); tNS=Find("Mirror.NetworkServer"); Assert.IsNotNull(tBall); Assert.IsNotNull(tNI); ballObj=new GameObject("BallSync"); ballObj.AddComponent(tNI); if(tNS!=null){pActive=tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); pActive?.SetValue(null,true,null);} ball=ballObj.AddComponent(tBall); SetField(ball,"mass",1f); SetField(ball,"radius",0.24f); SetField(ball,"pos", new Vector2(-0.5f, 0f)); SetField(ball,"vel", new Vector2(1.0f, 0.2f)); var setBounds=ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public|BindingFlags.Instance); setBounds.Invoke(ball, new object[]{ new Rect(-5,-5,10,10)});}    
    [TearDown] public void Teardown(){ pActive?.SetValue(null,false,null); UnityEngine.Object.DestroyImmediate(ballObj);}    

    [Test]
    public void FixedUpdate_SyncsTransformToPos()
    {
        var mi = tBall.GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance);
        Assert.IsNotNull(mi);
        Vector2 pBefore = GetField<Vector2>(ball, "pos");
        mi.Invoke(ball,null);
        Vector2 pAfter = GetField<Vector2>(ball, "pos");
        Vector2 trAfter = ballObj.transform.position;
        Assert.AreEqual(pAfter, trAfter, "Transform.position should track pos after physics step");
        Assert.AreNotEqual(pBefore, pAfter, "Position should advance due to non-zero velocity");
    }
}

public class HB_Ball_WallTangential_Tests
{
    GameObject ballObj; Component ball; Type tBall,tNI,tNS; System.Reflection.PropertyInfo pActive;
    Type Find(string name){foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()){var t=asm.GetType(name); if(t!=null) return t; try{var bn=asm.GetTypes().FirstOrDefault(x=>x.Name==name); if(bn!=null) return bn;}catch{}} return null;}
    void SetField(object o,string n,object v){var f=o.GetType().GetField(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null){f.SetValue(o,v);return;} var p=o.GetType().GetProperty(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null){p.SetValue(o,v,null);return;} throw new Exception($"Field/Property '{n}' not found on {o.GetType().Name}");}
    T GetField<T>(object o,string n){var f=o.GetType().GetField(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(f!=null) return (T)f.GetValue(o); var p=o.GetType().GetProperty(n, BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance); if(p!=null) return (T)p.GetValue(o,null); throw new Exception($"Field/Property '{n}' not found on {o.GetType().Name}");}

    [SetUp] public void Setup(){ tBall=Find("HB_Ball"); tNI=Find("Mirror.NetworkIdentity"); tNS=Find("Mirror.NetworkServer"); Assert.IsNotNull(tBall); Assert.IsNotNull(tNI); ballObj=new GameObject("BallTang"); ballObj.AddComponent(tNI); if(tNS!=null){pActive=tNS.GetProperty("active", BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic); pActive?.SetValue(null,true,null);} ball=ballObj.AddComponent(tBall); SetField(ball,"mass",1f); SetField(ball,"radius",0.24f); SetField(ball,"pos", Vector2.zero); SetField(ball,"vel", Vector2.zero); var setBounds=ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public|BindingFlags.Instance); setBounds.Invoke(ball, new object[]{ new Rect(-1.2f,-1.2f,2.4f,2.4f)});}    
    [TearDown] public void Teardown(){ pActive?.SetValue(null,false,null); UnityEngine.Object.DestroyImmediate(ballObj);}    

    [Test]
    public void LeftWall_Collision_PreservesTangentialComponent()
    {
        float left = GetField<float>(ball, "left");
        float radius = GetField<float>(ball, "radius");
        // moving down-left into the wall
        SetField(ball, "pos", new Vector2(left + radius + 0.01f, 0.5f));
        Vector2 vIn = new Vector2(-2.0f, -1.2f);
        SetField(ball, "vel", vIn);
        var mi = tBall.GetMethod("FixedUpdate", BindingFlags.NonPublic|BindingFlags.Instance);
        mi.Invoke(ball, null);
        Vector2 vOut = GetField<Vector2>(ball, "vel");
        // normal should be clamped to non-negative x (no inward after gentle thresholding), tangential (y) largely preserved
        Assert.GreaterOrEqual(vOut.x, 0f, "Normal component should not remain inward after collision");
        Assert.Less(Mathf.Abs(vOut.y - vIn.y), 0.6f, "Tangential component should be largely preserved (within tolerance)");
    }
}
