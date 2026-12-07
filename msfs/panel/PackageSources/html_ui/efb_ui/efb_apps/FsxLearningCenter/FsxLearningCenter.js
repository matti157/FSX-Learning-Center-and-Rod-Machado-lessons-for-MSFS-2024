// FSX Learning Center - app of the MSFS 2024 EFB (step 10, 7/12): the same page as the toolbar panel, the
// instructor's command center (http://127.0.0.1:PORT/?t=TOKEN, served by FsxLearningCenter.Instructor.exe), in a frame
// of the tablet. Port and token come from the config.js the setup writes for the toolbar panel.
//
// Written by hand, without the build of the EFB template: the EFB of MSFS 2024 gives the apps its container
// (window.EFB_API, Efb.use) and the avionics framework (window.msfssdk); the app and its view have the members the
// EFB calls (App and AppView of @microsoft/msfs-efb-api, MIT). Coherent GT: no ?? / ?.
(function () {
  'use strict';

  var BASE = 'coui://html_ui/efb_ui/efb_apps/FsxLearningCenter';
  var CONFIG = 'coui://html_ui/InGamePanels/RodMachadoLessons/config.js';
  var NAME = 'FSX Learning Center';   // 7/12: in the tablet the full name, app and screen
  var INTERNAL = 'FsxLearningCenter';

  function loadScript(src) {
    return new Promise(function (resolve) {
      var s = document.createElement('script');
      s.type = 'text/javascript';
      s.src = src;
      s.onload = function () { resolve(true); };
      s.onerror = function () { resolve(false); };
      document.head.appendChild(s);
    });
  }

  function pageUrl() {
    var c = window.RML_CONFIG || { port: 47317, token: '' };
    // panel=1: text sized for the screen (no Windows scaling in Coherent GT); efb=1: the tablet (its own text size)
    return 'http://127.0.0.1:' + c.port + '/?panel=1&efb=1&t=' + encodeURIComponent(c.token);
  }

  function makeView(sdk) {
    var FSComponent = sdk.FSComponent;
    // a class (not a function calling DisplayComponent): the framework's components are ES classes
    return class LearningCenterView extends sdk.DisplayComponent {
      constructor(props) {
        super(props);
        this.rootRef = FSComponent.createRef();
        this.frame = null;
        this.offline = null;
        this.retry = 0;
        this.inputFocused = false;
        this.onMessage = this.onMessage.bind(this);
      }
      render() {
        return FSComponent.buildComponent('div', { ref: this.rootRef, class: 'fsxlc-app' });
      }
      onAfterRender() {
        var root = this.rootRef.instance;
        var self = this;
        this.frame = document.createElement('iframe');
        this.frame.className = 'fsxlc-frame';
        this.offline = document.createElement('div');
        this.offline.className = 'fsxlc-offline';
        this.offline.innerHTML = '<b>' + NAME + '</b><br>The instructor is not running.<br>'
          + 'Start a lesson from Activities: the instructor starts with MSFS (exe.xml), '
          + 'or start "FSX Learning Center and Rod Machado lessons for MSFS 2024" from the Start menu.';
        root.appendChild(this.frame);
        root.appendChild(this.offline);
        // the page covers the text once it loads
        this.frame.addEventListener('load', function () { if (self.frame.src) self.offline.classList.add('fsxlc-hidden'); });
        this.frame.addEventListener('error', function () { self.offline.classList.remove('fsxlc-hidden'); });
        // the mouse wheel over the app must not zoom the MSFS camera (the page scrolls its lists itself)
        root.addEventListener('wheel', function (e) { e.stopPropagation(); });
        window.addEventListener('message', this.onMessage);
      }
      // typing in a field of the page (search, pilot's name): MSFS must not take the letters as key commands
      onMessage(e) {
        var what = e && e.data && e.data.rml;
        if (what === 'focus-input') this.focusInput(true);
        else if (what === 'blur-input') this.focusInput(false);
      }
      focusInput(on) {
        if (on === this.inputFocused) return;
        this.inputFocused = on;
        try {
          if (on) Coherent.trigger('FOCUS_INPUT_FIELD', 'fsxlc-input', '', '', '', false);
          else Coherent.trigger('UNFOCUS_INPUT_FIELD', 'fsxlc-input');
        } catch (x) { /* outside MSFS */ }
      }
      // shown: the page, again every 10 s while the instructor is away. Hidden: nothing loaded (the page polls the instructor)
      start() {
        var self = this;
        if (!this.frame) return;
        if (this.frame.src !== pageUrl()) this.frame.src = pageUrl();
        clearInterval(this.retry);
        this.retry = setInterval(function () {
          if (!self.offline.classList.contains('fsxlc-hidden')) { self.frame.src = ''; self.frame.src = pageUrl(); }
        }, 10000);
      }
      stop() {
        this.focusInput(false);
        clearInterval(this.retry);
        if (this.frame) this.frame.src = '';
        if (this.offline) this.offline.classList.remove('fsxlc-hidden');
      }
      // the members of AppView the EFB calls
      onOpen() { this.start(); }
      onResume() { this.start(); }
      onPause() { this.stop(); }
      onClose() { this.stop(); }
      onUpdate() { }
      registerViews() { }
      routeGamepadInteractionEvent() { }
      handlePageKeyAction() { }
      destroy() {
        this.stop();
        window.removeEventListener('message', this.onMessage);
        super.destroy();
      }
    };
  }

  function makeApp(sdk, View) {
    function LearningCenterApp() {
      this.available = sdk.Subject.create(true);
      this.BootMode = 0;      // AppBootMode.COLD: built when opened
      this.SuspendMode = 0;   // AppSuspendMode.SLEEP: hidden when another app is opened (onPause)
      this._isInstalled = false;
      this._isReady = false;
      this._favoriteIndex = -1;
      this.bus = null;
      this.props = null;
    }
    LearningCenterApp.prototype._install = function (props) {
      var self = this;
      if (this._isInstalled) return Promise.reject('App already installed.');
      this._isInstalled = true;
      this.props = props || {};
      this.bus = this.props.bus;
      this._favoriteIndex = this.props.favoriteIndex == null ? -1 : this.props.favoriteIndex;
      return this.install(props).then(function () {
        self._isReady = true;
        try { Coherent.trigger('EFB_APP_INSTALLED', self.name, self.internalName); } catch (x) { /* outside MSFS */ }
      });
    };
    LearningCenterApp.prototype.install = function () {
      var css = BASE + '/FsxLearningCenter.css';
      var efb = window.EFB_API;
      var styles = efb && typeof efb.loadCss === 'function' ? efb.loadCss(css).catch(function () { }) : Promise.resolve();
      return Promise.all([styles, loadScript(CONFIG)]).then(function () { });
    };
    LearningCenterApp.prototype.render = function () {
      var p = this.props || {};
      return sdk.FSComponent.buildComponent(View, {
        bus: this.bus, unitsSettingManager: p.unitsSettingManager, efbSettingsManager: p.efbSettingsManager,
        notificationManager: p.notificationManager, onboardingManager: p.onboardingManager,
      });
    };
    Object.defineProperties(LearningCenterApp.prototype, {
      name: { get: function () { return NAME; } },
      internalName: { get: function () { return INTERNAL; } },
      icon: { get: function () { return BASE + '/Assets/app-icon.svg'; } },
      isReady: { get: function () { return this._isReady; } },
      compatibleAircraftModels: { get: function () { return undefined; } },
      favoriteIndex: { get: function () { return this._favoriteIndex; }, set: function (i) { this._favoriteIndex = i; } },
      unitsSettingsManager: { get: function () { return this.props && this.props.unitsSettingManager; } },
      efbSettingsManager: { get: function () { return this.props && this.props.efbSettingsManager; } },
      notificationManager: { get: function () { return this.props && this.props.notificationManager; } },
      onboardingManager: { get: function () { return this.props && this.props.onboardingManager; } },
    });
    return LearningCenterApp;
  }

  // the EFB loads the apps' scripts before its container has the bus (Efb.use throws until then): try again for 10 s
  var tries = 0;
  var timer = setInterval(function () {
    tries++;
    var sdk = window.msfssdk, efb = window.EFB_API;
    if (sdk && efb && typeof efb.use === 'function') {
      try {
        efb.use(makeApp(sdk, makeView(sdk)));
        clearInterval(timer);
        return;
      } catch (e) { /* bus not ready yet */ }
    }
    if (tries > 200) { clearInterval(timer); console.error('[FSX Learning Center] the EFB did not accept the app'); }
  }, 50);
})();
