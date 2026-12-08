// Скриншоты страниц для проверки внешнего вида и для отчёта: node shots.js <папка> [адрес]
const { chromium } = require('/opt/node22/lib/node_modules/playwright');
const out = process.argv[2], base = process.argv.slice(3).find(a => a.startsWith('http')) || 'http://127.0.0.1:5090';
const pages = [
  [null, 'home', '/'], [null, 'movies', '/Movies'], [null, 'movie', '/Movies/Details/1'], [null, 'schedule', '/Schedule'], [null, 'cinemas', '/Cinemas'], [null, 'promotions', '/Promotions'],
  ['viewer:Viewer123', 'buy', '/Tickets/Buy/{sid}'], ['viewer:Viewer123', 'cabinet', '/Cabinet'], ['viewer:Viewer123', 'bonuses', '/Cabinet/Bonuses'],
  ['kassa1:Cashier123', 'cashier', '/Cashier'], ['kassa1:Cashier123', 'bar', '/Cashier/Bar'], ['kassa1:Cashier123', 'shift', '/Cashier/Shift'],
  ['kontrol:Control123', 'control', '/Control'],
  ['admin:Admin123', 'dashboard', '/Manage'], ['admin:Admin123', 'halledit', '/Manage/HallEdit/1'], ['admin:Admin123', 'sessions', '/Manage/Sessions'],
  ['admin:Admin123', 'reports', '/Reports?Tab=sales'], ['admin:Admin123', 'forecast', '/Reports?Tab=forecast'], ['admin:Admin123', 'staff', '/Manage/Staff?Cinema=1'],
];
(async () => {
  const b = await chromium.launch();
  const mobile = process.argv.includes('--mobile');
  for (const [who, name, path] of pages) {
    const ctx = await b.newContext(mobile ? { viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true } : { viewport: { width: 1400, height: 900 }, deviceScaleFactor: 1 });
    const p = await ctx.newPage();
    if (who) {
      const [u, pw] = who.split(':');
      await p.goto(base + '/Account/Login'); await p.fill('#Login', u); await p.fill('#Password', pw);
      await Promise.all([p.waitForNavigation(), p.click('form button.btn-primary')]);
    }
    let url = path;
    if (url.includes('{sid}')) {
      await p.goto(base + '/Schedule?Date=' + new Date(Date.now() + 86400000).toISOString().slice(0, 10));
      const href = await p.locator('a[href^="/Tickets/Buy/"]').first().getAttribute('href');
      url = href;
    }
    await p.goto(base + url); await p.waitForTimeout(700);
    await p.screenshot({ path: `${out}/${mobile ? 'm-' : ''}${name}.png`, fullPage: !mobile });
    await ctx.close();
  }
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
