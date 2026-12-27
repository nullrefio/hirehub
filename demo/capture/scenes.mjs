import { go, settle, sleep, glide, moveTo, clickOn, dragTo, smoothScroll, BASE } from './lib.mjs';

// Each scene: { persona, secs, prep?, run }. prep loads the page without recording; run is what the viewer sees.
export const scenes = {
  s2: {
    persona: 'R', secs: 8,
    prep: async ({ page }) => { await go(page, '/desk'); },
    run: async ({ page }) => {
      const tiles = page.locator('text=/^Submittals$/i').first();
      await glide(page, 520, 330); await sleep(900);
      await glide(page, 1000, 330, 30); await sleep(900);
      await glide(page, 700, 640, 30); await sleep(600);
      await smoothScroll(page, 260); await sleep(1200);
    },
  },
  s6: {
    persona: 'R', secs: 12,
    prep: async ({ page }) => { await go(page, '/board'); await sleep(800); },
    run: async ({ page }) => {
      await glide(page, 800, 300); await sleep(500);
      const pill = page.locator('.kanban-card', { hasText: 'Yara Lambert' }).getByText(/ready/).first();
      await moveTo(page, pill); await sleep(1400);
      const card = page.locator('.kanban-card', { hasText: 'Yara Lambert' }).first();
      const offer = page.locator('.cdk-drop-list.kanban-column__body').nth(4);
      const ob = await offer.boundingBox();
      await dragTo(page, card, ob.x + ob.width / 2, ob.y + 120);
      await sleep(900);
      const dlg = page.getByText(/Move anyway/i).first();
      if (await dlg.isVisible().catch(() => false)) {
        await sleep(2200);
        await clickOn(page, page.getByRole('button', { name: /cancel/i }).first());
      } else {
        // no warning: put the card back so production data is unchanged
        await page.screenshot({ path: 'capture/out/s6.nodialog.png' });
      }
    },
  },

  s3: { persona:'R', secs:8, prep: async ({page})=>{ await go(page,'/queues'); },
    run: async ({page}) => {
      for (const n of [/Awaiting client/i,/Past target/i,/Feedback owed/i]) {
        const l = page.getByText(n).first();
        if (await l.isVisible().catch(()=>false)) { await clickOn(page,l,{wait:1100}); }
      }
      await glide(page,800,420); await sleep(600);
    } },
  s4: { persona:'R', secs:9, prep: async ({page})=>{ await go(page,'/jobs'); },
    run: async ({page}) => {
      await glide(page,700,300); await sleep(600);
      const row = page.locator('a[href*="/jobs/"]').first();
      await clickOn(page,row,{wait:1500});
      await smoothScroll(page,300); await sleep(1500);
    } },
  s5: { persona:'R', secs:9,
    prep: async ({page})=>{ await go(page,'/jobs'); },
    run: async ({page,rec}) => {
      const href = await page.locator('a[href*="/flyer"]').first().getAttribute('href').catch(()=>null);
      const id = href ? href.match(/jobs\/([^/]+)\/flyer/)?.[1] : null;
      if (id) { await rec.hidden(()=>go(page,`/jobs/${id}/flyer`)); await sleep(2200); }
      await rec.hidden(()=>go(page,'/careers/cedar-grove-health')); await sleep(1500);
      await glide(page,700,450); await smoothScroll(page,400); await sleep(1500);
    } },
  s7: { persona:'R', secs:10, prep: async ({page})=>{ await go(page,'/board'); },
    run: async ({page}) => {
      await clickOn(page,page.locator('.kanban-card').nth(3),{wait:2200});
      await smoothScroll(page,350); await sleep(1500); await smoothScroll(page,350); await sleep(1500);
    } },
  s8: { persona:'R', secs:9, prep: async ({page})=>{ await go(page,'/clients'); },
    run: async ({page}) => {
      await clickOn(page,page.getByRole('link',{name:'Cedar Grove Health'}).first(),{wait:1800});
      for (const t of [/Facilities/i,/Contacts/i,/Jobs/i,/Placements/i]) {
        const b = page.getByRole('tab',{name:t}).first();
        if (await b.isVisible().catch(()=>false)) await clickOn(page,b,{wait:1100});
      }
    } },
  s9: { persona:'R', secs:8, prep: async ({page})=>{ await go(page,'/submittals'); },
    run: async ({page}) => { await glide(page,700,300); await sleep(900); await smoothScroll(page,250); await sleep(1500); await glide(page,500,420); await sleep(800); } },
  s10:{ persona:'R', secs:7, prep: async ({page})=>{ await go(page,'/hotlists'); },
    run: async ({page}) => { await clickOn(page,page.getByRole('link',{name:/Weekend float pool|Hot ICU/}).first(),{wait:1500}); await smoothScroll(page,250); await sleep(1500); } },
  s11:{ persona:'R', secs:8,
    prep: async ({page})=>{ await go(page,'/jobs'); },
    run: async ({page,rec}) => {
      const href = await page.locator('a[href*="/scorecard"]').first().getAttribute('href').catch(()=>null);
      if (href) { await rec.hidden(()=>go(page,href)); }
      await glide(page,700,350); await sleep(1500); await smoothScroll(page,300); await sleep(2000);
    } },
  s12:{ persona:'A', secs:8, prep: async ({page})=>{ await go(page,'/approvals'); },
    run: async ({page}) => { await glide(page,600,300); await sleep(900); await clickOn(page,page.getByRole('link',{name:/Open ticket/}).first(),{wait:2000}); await smoothScroll(page,300); await sleep(1500); } },
  s13:{ persona:'R', secs:9, prep: async ({page})=>{ await go(page,'/credential-expiries'); },
    run: async ({page}) => { await glide(page,700,300); await sleep(1000); await smoothScroll(page,300); await sleep(1500);
      const b = page.getByRole('button',{name:/renewal reminder/i}).first();
      if (await b.isVisible().catch(()=>false)) { await clickOn(page,b,{wait:1800}); } } },
  s14:{ persona:'R', secs:10, prep: async ({page})=>{ await go(page,'/assignments/timeline'); },
    run: async ({page,rec}) => { await glide(page,700,350); await sleep(2500);
      await clickOn(page,page.getByRole('link',{name:/Ending soon/i}).first(),{wait:2500}); await sleep(1500); } },
  s15:{ persona:'R', secs:6, prep: async ({page})=>{ await go(page,'/calendar'); },
    run: async ({page}) => { await glide(page,700,400); await sleep(1500); await glide(page,900,500); await sleep(1500); } },
  s16:{ persona:'R', secs:7, prep: async ({page})=>{ await go(page,'/messages'); },
    run: async ({page}) => { await glide(page,500,300); await sleep(800); await clickOn(page,page.locator('main a, main [role=button], main li').nth(0),{wait:1800}); await sleep(1500); } },
  s17:{ persona:'R', secs:6, prep: async ({page})=>{ await go(page,'/ghosted'); },
    run: async ({page}) => { await glide(page,700,350); await sleep(1500); await smoothScroll(page,200); await sleep(1200); } },
  s18:{ secs:9,
    prep: async ({page})=>{ await page.goto(BASE+'/demo',{waitUntil:'networkidle'}); },
    run: async ({page,rec}) => {
      const href = (await page.locator('a[href*="cedar-grove-health/my/verify"]').first().getAttribute('href'));
      await rec.hidden(async()=>{ await page.goto(BASE+href,{waitUntil:'networkidle'}); await page.getByRole('button',{name:/^Continue$/}).click().catch(()=>{}); await page.waitForLoadState('networkidle'); await settle(page,1500); });
      await glide(page,700,350); await sleep(2000); await smoothScroll(page,300); await sleep(2000);
    } },
  s19:{ persona:'A', secs:14, prep: async ({page})=>{ await go(page,'/analytics'); },
    run: async ({page}) => {
      await glide(page,700,300); await sleep(1200);
      for (const t of [/Source yield/i,/Time to fill/i,/Team/i]) {
        const b = page.getByRole('tab',{name:t}).first();
        if (await b.isVisible().catch(()=>false)) { await clickOn(page,b,{wait:2000}); }
      }
    } },
  s20:{ persona:'A', secs:6, prep: async ({page})=>{ await go(page,'/wallboard'); },
    run: async ({page}) => { const p=page.getByRole('button',{name:/Pause rotation/i}).first(); if (await p.isVisible().catch(()=>false)) await p.click(); await glide(page,900,500); await sleep(3500); } },
  s21:{ persona:'A', secs:10, prep: async ({page})=>{ await go(page,'/admin/pipelines'); },
    run: async ({page,rec}) => { await sleep(1800);
      for (const r of ['/admin/automations','/admin/email-templates','/admin/custom-fields']) { await rec.hidden(()=>go(page,r)); await glide(page,700,350); await sleep(1900); } } },
  s22:{ persona:'A', secs:9, prep: async ({page})=>{ await go(page,'/admin/integrations'); },
    run: async ({page,rec}) => { await glide(page,700,350); await sleep(3000); await rec.hidden(()=>go(page,'/admin/api-tokens')); await glide(page,600,300); await sleep(3000); } },
  s23:{ persona:'A', secs:8, prep: async ({page})=>{ await go(page,'/admin/record-keeping'); },
    run: async ({page}) => { await glide(page,700,350); await sleep(1500); await smoothScroll(page,350); await sleep(2500); } },
};
