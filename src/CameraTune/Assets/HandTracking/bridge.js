(() => {
  "use strict";

  // Prefer local vendor (copied next to the app on publish). CDN is fallback only.
  const HANDS_LOCAL = "vendor/hands/";
  const HANDS_CDN = "https://cdn.jsdelivr.net/npm/@mediapipe/hands@0.4.1675469240/";
  const video = document.getElementById("video");
  const canvas = document.getElementById("canvas");
  const ctx = canvas.getContext("2d");
  const hud = document.getElementById("hud");
  const boot = document.getElementById("boot");

  let hands = null;
  let stream = null;
  let running = false;
  let mirror = true;
  let rafId = 0;
  let busy = false;
  let frameCount = 0;
  let fps = 30;
  let fpsStamp = performance.now();
  let lastPost = 0;
  let handsBase = HANDS_LOCAL;
  let cameraOp = Promise.resolve();
  let permissionGranted = false;

  function post(msg) {
    try {
      if (window.chrome && chrome.webview) {
        // Always post a JSON string. Nested landmark arrays via postMessage(object)
        // are unreliable in some WebView2 builds — host then never updates OpennessBus
        // while the in-page skeleton still draws (tracking "works", autotune silent).
        chrome.webview.postMessage(JSON.stringify(msg));
      }
    } catch (_) {
      /* host not ready */
    }
  }

  function setBoot(text) {
    if (!boot) return;
    if (!text) {
      boot.style.display = "none";
      boot.textContent = "";
      return;
    }
    boot.style.display = "flex";
    boot.textContent = text;
  }

  function setHud(text) {
    if (!text) {
      hud.classList.remove("visible");
      hud.textContent = "";
      return;
    }
    hud.textContent = text;
    hud.classList.add("visible");
  }

  function queueCameraOp(fn) {
    const next = cameraOp.then(fn, fn);
    cameraOp = next.catch(() => {});
    return next;
  }

  async function listDevices() {
    // Do not open a second exclusive capture while the live stream is running —
    // on Windows that often yields NotReadableError / steals the device.
    if (!stream && !permissionGranted) {
      try {
        const probe = await navigator.mediaDevices.getUserMedia({
          video: true,
          audio: false
        });
        permissionGranted = true;
        probe.getTracks().forEach((t) => t.stop());
        // Brief yield so the driver releases the device before startCamera.
        await new Promise((r) => setTimeout(r, 120));
      } catch (_) {
        /* enumerate may still work without labels */
      }
    }

    const all = await navigator.mediaDevices.enumerateDevices();
    const devices = all
      .filter((d) => d.kind === "videoinput")
      .map((d, i) => ({
        deviceId: d.deviceId,
        label: d.label && d.label.trim() ? d.label.trim() : `Camera ${i}`
      }));
    post({ type: "devices", devices });
    return devices;
  }

  async function stopCamera() {
    running = false;
    if (rafId) {
      cancelAnimationFrame(rafId);
      rafId = 0;
    }
    if (stream) {
      stream.getTracks().forEach((t) => t.stop());
      stream = null;
    }
    video.srcObject = null;
    ctx.clearRect(0, 0, canvas.width || 1, canvas.height || 1);
    setHud("");
    post({ type: "hand", present: false });
  }

  async function openStream(deviceId) {
    const base = {
      width: { ideal: 1280 },
      height: { ideal: 720 },
      frameRate: { ideal: 30 }
    };

    if (deviceId) {
      try {
        return await navigator.mediaDevices.getUserMedia({
          audio: false,
          video: Object.assign({}, base, { deviceId: { exact: deviceId } })
        });
      } catch (err) {
        // Stale/wrong deviceId or exclusive lock → fall back to any camera.
        if (
          err &&
          (err.name === "OverconstrainedError" ||
            err.name === "NotFoundError" ||
            err.name === "NotReadableError")
        ) {
          await new Promise((r) => setTimeout(r, 150));
        } else {
          throw err;
        }
      }
    }

    return navigator.mediaDevices.getUserMedia({
      audio: false,
      video: Object.assign({}, base, { facingMode: "user" })
    });
  }

  async function startCamera(deviceId) {
    await stopCamera();
    setBoot("Starting camera…");
    post({ type: "status", status: "starting" });

    try {
      stream = await openStream(deviceId || null);
      permissionGranted = true;
    } catch (err) {
      const denied =
        err && (err.name === "NotAllowedError" || err.name === "PermissionDeniedError");
      post({
        type: "status",
        status: denied ? "denied" : "error",
        detail: String(err && err.message ? err.message : err)
      });
      setBoot(denied ? "Camera permission denied" : "Camera error");
      return;
    }

    video.srcObject = stream;
    await video.play();

    // Wait for dimensions
    if (video.videoWidth === 0) {
      await new Promise((resolve) => {
        video.onloadedmetadata = () => resolve();
      });
    }

    canvas.width = video.videoWidth || 1280;
    canvas.height = video.videoHeight || 720;
    running = true;
    setBoot("");
    post({ type: "status", status: "running" });
    tick();
  }

  function tick() {
    if (!running) return;
    rafId = requestAnimationFrame(tick);
    if (busy || !hands || video.readyState < 2) return;
    busy = true;
    hands
      .send({ image: video })
      .catch(() => {})
      .finally(() => {
        busy = false;
      });
  }

  function onResults(results) {
    const w = results.image.width;
    const h = results.image.height;
    if (canvas.width !== w || canvas.height !== h) {
      canvas.width = w;
      canvas.height = h;
    }

    ctx.save();
    ctx.clearRect(0, 0, w, h);
    ctx.drawImage(results.image, 0, 0, w, h);

    const multi = results.multiHandLandmarks || [];
    const handed = results.multiHandedness || [];

    if (multi.length > 0) {
      const landmarks = multi[0];
      const handInfo = handed[0] || {};
      const label = handInfo.label || "Right";
      const score = typeof handInfo.score === "number" ? handInfo.score : 0.9;

      drawConnectors(ctx, landmarks, HAND_CONNECTIONS, {
        color: "#E8F5EF",
        lineWidth: 3
      });
      drawLandmarks(ctx, landmarks, {
        color: "#2EE59D",
        lineWidth: 1,
        radius: (data) => (data.index % 4 === 0 ? 5 : 3.5)
      });

      frameCount++;
      const now = performance.now();
      if (now - fpsStamp >= 1000) {
        fps = (frameCount * 1000) / (now - fpsStamp);
        frameCount = 0;
        fpsStamp = now;
      }

      // Throttle host messages slightly (~60 Hz max)
      if (now - lastPost >= 16) {
        lastPost = now;
        const packed = landmarks.map((p) => [p.x, p.y, p.z || 0]);
        post({
          type: "hand",
          present: true,
          landmarks: packed,
          handedness: label,
          score,
          width: w,
          height: h,
          fps,
          mirror
        });
        setHud(`${label} · ${fps.toFixed(0)} fps`);
      }
    } else {
      const now = performance.now();
      if (now - lastPost >= 16) {
        lastPost = now;
        post({ type: "hand", present: false });
        setHud("");
      }
    }

    ctx.restore();
  }

  function resolveHandsFile(base, file) {
    // Absolute URLs are required: MediaPipe loads WASM/workers where relative
    // paths resolve against the wrong base under WebView2 virtual hosts.
    try {
      return new URL(base + file, location.href).href;
    } catch (_) {
      return base + file;
    }
  }

  async function probeVendorFile(base, file) {
    const url = resolveHandsFile(base, file);
    try {
      // Virtual-host folder mapping often rejects HEAD — prefer a 1-byte Range GET.
      let res = await fetch(url, {
        method: "GET",
        headers: { Range: "bytes=0-0" },
        cache: "no-cache"
      });
      if (res.ok || res.status === 206) return true;
      if (res.status === 405 || res.status === 501) {
        res = await fetch(url, { method: "HEAD", cache: "no-cache" });
        return res.ok;
      }
      return false;
    } catch (_) {
      return false;
    }
  }

  async function probeLocalVendor() {
    // Landmark .tflite is fetched at initialize() — packed .data alone is not enough.
    const required = [
      "hands.binarypb",
      "hands_solution_packed_assets.data",
      "hand_landmark_full.tflite"
    ];
    for (const file of required) {
      if (!(await probeVendorFile(HANDS_LOCAL, file))) return false;
    }
    return true;
  }

  async function createHands(base) {
    handsBase = base;
    const instance = new Hands({
      locateFile: (file) => resolveHandsFile(base, file)
    });
    instance.setOptions({
      selfieMode: mirror,
      maxNumHands: 1,
      modelComplexity: 1,
      minDetectionConfidence: 0.6,
      minTrackingConfidence: 0.6
    });
    instance.onResults(onResults);
    await instance.initialize();
    return instance;
  }

  async function initHands() {
    if (typeof Hands !== "function") {
      throw new Error(
        "MediaPipe Hands script missing (vendor/hands/hands.js did not load)."
      );
    }

    const hasLocal = await probeLocalVendor();
    if (hasLocal) {
      setBoot("Loading MediaPipe Hands (local)…");
      try {
        hands = await createHands(HANDS_LOCAL);
        return;
      } catch (localErr) {
        const detail = String(localErr && localErr.message ? localErr.message : localErr);
        setBoot("Local Hands failed — trying CDN…\n" + detail);
      }
    } else {
      setBoot("Local Hands incomplete (need WASM + hand_landmark_*.tflite) — CDN…");
    }

    try {
      hands = await createHands(HANDS_CDN);
    } catch (cdnErr) {
      const detail = String(cdnErr && cdnErr.message ? cdnErr.message : cdnErr);
      throw new Error(
        "MediaPipe Hands init failed (local vendor + CDN). " +
          "Check Assets/HandTracking/vendor/hands includes hand_landmark_full.tflite. " +
          detail
      );
    }
  }

  async function applyMirror(next) {
    mirror = !!next;
    if (hands) {
      hands.setOptions({
        selfieMode: mirror,
        maxNumHands: 1,
        modelComplexity: 1,
        minDetectionConfidence: 0.6,
        minTrackingConfidence: 0.6
      });
    }
  }

  async function onHostMessage(data) {
    let msg = data;
    if (typeof data === "string") {
      try {
        msg = JSON.parse(data);
      } catch {
        return;
      }
    }
    if (!msg || typeof msg !== "object") return;

    switch (msg.cmd) {
      case "listDevices":
        await queueCameraOp(() => listDevices());
        break;
      case "start":
        await queueCameraOp(() => startCamera(msg.deviceId || null));
        break;
      case "stop":
        await queueCameraOp(async () => {
          await stopCamera();
          post({ type: "status", status: "idle" });
        });
        break;
      case "setMirror":
        await applyMirror(msg.mirror !== false);
        break;
      default:
        break;
    }
  }

  async function bootApp() {
    try {
      setBoot("Loading MediaPipe Hands…");
      await initHands();
      setBoot("Ready");
      // Host drives listDevices/start after "ready" — avoid a second getUserMedia race.
      post({ type: "ready" });
    } catch (err) {
      const detail = String(err && err.message ? err.message : err);
      setBoot(
        "MediaPipe load failed.\n" +
          "Need vendor/hands (WASM + hand_landmark_full.tflite) or CDN access.\n" +
          "Run scripts/vendor-hands.ps1, then rebuild.\n" +
          detail
      );
      post({
        type: "status",
        status: "error",
        detail: "MediaPipe: " + detail
      });
    }
  }

  if (window.chrome && chrome.webview) {
    chrome.webview.addEventListener("message", (event) => {
      onHostMessage(event.data);
    });
  }

  bootApp();
})();
