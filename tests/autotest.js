const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch(); const p = await b.newPage();
  await p.goto((process.argv[2] || 'http://localhost:8765/') + '?autotest=' + (process.argv[3] || 20));
  await p.waitForFunction(() => /No problems found|Problems:/.test(document.body.innerText), null, { timeout: 280000 });
  console.log(await p.innerText('body')); await b.close();
})();
