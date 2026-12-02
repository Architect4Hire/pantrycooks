// Karma configuration, shared by both test projects (pantry-cooks-ui and pantry-cooks). Angular's generated
// default with one change, carried over from CreatorPantry: specs run in headless Chrome at a fixed window size.
//
// Headless, because a visible Chrome only matches `:focus` while its window has system focus, so every spec that
// checks a focus ring would fail whenever the developer clicked elsewhere during a run. A fixed size, because
// layout specs that measure where things land assume a desktop width; headless otherwise opens at 800x600.
//
// For a visible browser to debug in, pass `--browsers=Chrome` to `ng test`.

module.exports = function (config) {
  config.set({
    basePath: '',
    frameworks: ['jasmine'],
    plugins: [
      require('karma-jasmine'),
      require('karma-chrome-launcher'),
      require('karma-jasmine-html-reporter'),
      require('karma-coverage'),
    ],
    jasmineHtmlReporter: {
      suppressAll: true,
    },
    coverageReporter: {
      dir: require('path').join(__dirname, './coverage'),
      subdir: '.',
      reporters: [{ type: 'html' }, { type: 'text-summary' }],
    },
    reporters: ['progress', 'kjhtml'],
    customLaunchers: {
      ChromeHeadlessDesktop: {
        base: 'ChromeHeadless',
        flags: ['--window-size=1440,900'],
      },
    },
    browsers: ['ChromeHeadlessDesktop'],
    restartOnFileChange: true,
  });
};
