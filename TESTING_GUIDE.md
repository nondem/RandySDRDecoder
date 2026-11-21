# Audio Loopback Testing Guide

## Current Device Status (from scan at 18:28:25)

### ✅ Your Target Device: Realtek Digital Output
```
ID: {0.0.0.00000000}.{c39ee9c1-d81a-4165-94ca-5d00cbf0aea9}
Volume: 68% | Sessions: 1 | Default: NO | Muted: NO
Status: SIGNAL DETECTED ✅
```

### 🎯 Alternative Test Device (Default): HDMI Display Audio
```
ID: {0.0.0.00000000}.{db2f9d1a-43ee-4fff-b977-07ca73cf4b01}
Volume: 70.4% | Sessions: 3 | Default: YES | Muted: NO
Status: SIGNAL DETECTED ✅
```

---

## 📋 Testing Procedure

### Step 1: Test with Default Device First (EASIEST)

**Why:** Default devices have the best loopback support on most systems.

**Action:**
1. Select **"HDMI (3- HD Audio Driver for Display Audio)"** from device list
2. Click **"Start Live Tap"**
3. Watch for DataAvailable events in logs

**Expected Result:** Should work immediately since it's the default with 3 active sessions.

---

### Step 2: Test Realtek Digital Output (YOUR TARGET)

**Prerequisites:**
- ✅ Audio IS playing through Realtek Digital Output (confirmed by scan)
- ⚠️ Device is NOT set as Windows default
- ⚠️ May need physical S/PDIF cable connected

**Action:**
1. Select **"Realtek Digital Output"** from device list
2. Click **"Start Live Tap"**
3. Watch logs for:
   - "COM initialized for WASAPI loopback capture (once at startup)" ✅
   - "Device Audio Sessions Count: 1" ✅
   - "Capture ShareMode: Shared" ✅
   - DataAvailable events firing

**If NO DataAvailable events after 5 seconds:**

#### Try these fixes:

**A. Set as Windows Default Playback:**
```
1. Right-click speaker icon → Sounds
2. Go to "Playback" tab
3. Find "Realtek Digital Output"
4. Right-click → "Set as Default Device"
5. Click OK
6. Try "Start Live Tap" again
```

**B. Check S/PDIF Cable Connection:**
```
Some Realtek digital outputs require a physical connection:
- Connect optical cable to S/PDIF port
- OR connect coaxial cable (RCA)
- Wait 2-3 seconds for device to activate
- Try "Start Live Tap" again
```

**C. Use Realtek HD Audio Manager:**
```
1. Open Realtek HD Audio Manager
2. Find "Digital Output" settings
3. Enable "Loopback" or "Stereo Mix" if available
4. OR ensure digital output is enabled
5. Try "Start Live Tap" again
```

---

### Step 3: Verify COM Initialization Fixed

**Check logs for:**
```
✅ "COM initialized for WASAPI loopback capture (once at startup)"
```

**If you see this ONCE at startup, the fix is working!**

**Before fix, you would have seen:**
```
❌ "COM initialized for WASAPI loopback capture" (each start)
❌ CoUninitialize errors (between starts/stops)
```

---

### Step 4: Monitor DataAvailable Events

**Expected log output when audio IS playing:**
```
[DATA] DataAvailable #1 at 18:29:00.123, samples: 4096, total: 4096
[DATA] DataAvailable #2 at 18:29:00.150, samples: 4096, total: 8192
[DATA] DataAvailable #3 at 18:29:00.175, samples: 4096, total: 12288
```

**If you see NO DataAvailable events:**
- Check if audio is actually routing to the selected device
- Verify device volume is not muted in Windows
- Try a different device (HDMI default works best)

---

## 🎯 Quick Decision Tree

```
Start Live Tap
    │
    ├─→ DataAvailable events firing? → YES → ✅ WORKING!
    │
    └─→ NO events after 5 seconds?
            │
            ├─→ Using HDMI (default)? → Try Realtek Digital Output
            │
            ├─→ Using Realtek Digital?
            │       │
            │       ├─→ Set as Windows Default? → YES → ✅ Try again
            │       │                            NO
            │       │                              │
            │       │                              └─→ Do it! (see Step 2A)
            │       │
            │       ├─→ S/PDIF cable connected? → YES → ✅ Try again
            │       │                            NO
            │       │                              │
            │       │                              └─→ Connect cable or try HDMI
            │       │
            │       └─→ Realtek HD Audio Manager loopback enabled? → YES → ✅ Try again
            │                                                        NO
            │                                                          │
            │                                                          └─→ Enable it in Realtek manager
            │
            └─→ Using other device? → Switch to HDMI (default) for testing
```

---

## 📊 Expected Behavior After Our Fixes

### ✅ What Should Work Now:
1. **Multiple start/stop cycles** without COM errors
2. **Clear warnings** when no audio sessions detected
3. **ShareMode explicitly set** to Shared
4. **Better diagnostic logs** showing what's happening

### ⚠️ What Might Still Fail (Device-Specific):
1. **Realtek Digital Output loopback** - Driver may not support it
2. **Digital outputs without cable** - May need physical connection
3. **Virtual cables** - Some don't support loopback capture

---

## 🔧 If Realtek Digital Still Doesn't Work

### Option A: Use Stereo Mix Instead
```
1. Right-click speaker icon → Sounds
2. Playback tab → Right-click empty space → "Show Disabled Devices"
3. Find "Stereo Mix" (may be under Realtek HD Audio)
4. Right-click → Enable
5. Set as Default Device
6. Use Stereo Mix for loopback capture
```

### Option B: Use VB-Audio Virtual Cable
```
1. You already have VB-Cable installed ✅
2. Route audio to "CABLE Input (VB-Audio Virtual Cable)"
3. Select it in your app
4. Should work reliably (confirmed by scan - 100% volume)
```

### Option C: Upgrade to NAudio 3.x
```
The new WasapiRecorderBuilder API has better format negotiation:
- Better support for digital outputs
- Explicit format configuration
- More reliable loopback capture
```

---

## 📝 Test Results Template

Use this to document your testing:

```
Test Date: __________
Device Tested: _________________________
Windows Default: YES / NO
S/PDIF Cable Connected: YES / NO
Realtek Manager Loopback Enabled: YES / NO

Results:
- COM Initialized: YES / NO
- DataAvailable Events: YES / NO (Count: _____)
- Samples Captured: YES / NO (Total: _____)
- Status: WORKING / NOT WORKING

Notes:
_____________________________________________
_____________________________________________
```

---

## 🎉 Success Criteria

You know it's working when you see:
1. ✅ "COM initialized for WASAPI loopback capture (once at startup)" in logs
2. ✅ DataAvailable events firing continuously
3. ✅ Total samples increasing over time
4. ✅ Signal meter showing activity
5. ✅ Can start/stop multiple times without errors

---

**Good luck with testing! The fixes we implemented should resolve the COM initialization issues. If Realtek Digital Output still doesn't work, try the HDMI default device first to confirm loopback works at all.**
