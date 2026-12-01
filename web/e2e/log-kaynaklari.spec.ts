import { readFileSync } from "node:fs";
import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Locator, type Page } from "@playwright/test";
import { aktarilmisKaynakEkle, anahtarlaGonder, appUrl, elleAnahtarEkle, girisYap, kaydinServisi, kaynaklariTemizle, sql, sqlInBackground, yeniServisAdi } from "./seed";

// Spec 0017 — "Log kaynakları" ekranı: kaynak ekleme, bir kez gösterilen API anahtarı, yenileme ve iptal. Uçların yetki,
// no-store, maskeleme ve eşzamanlılık davranışı Api testlerindedir (LogKaynagiTestleri, LogKaynagiDeposuTestleri).

const EKRAN = "/log-kaynaklari";
const GENEL_HATA = "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.";
const UYARI = "Bu anahtar bir daha gösterilmez. Şimdi kopyalayıp uygulamanıza girin.";
const ANAHTAR = /^aih_[0-9a-f]{48}$/;
const wcag21aa = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

test.beforeEach(async () => {
  await kaynaklariTemizle();
});
test.afterEach(async () => {
  await kaynaklariTemizle();
});

function arti(page: Page) {
  return page.getByRole("main").getByRole("button", { name: "Log kaynağı ekle", exact: true });
}

function pencere(page: Page) {
  return page.getByRole("dialog");
}

function adAlani(page: Page) {
  return pencere(page).getByLabel("ServiceName");
}

function kaydet(page: Page) {
  return pencere(page).getByRole("button", { name: /^(Kaydet|Kaydediliyor…)$/ });
}

function anahtarAlani(page: Page) {
  return pencere(page).getByLabel("API anahtarı");
}

function satir(page: Page, ad: string) {
  return page.getByRole("list", { name: "Log kaynakları" }).getByRole("listitem").filter({ has: page.getByRole("heading", { name: ad, exact: true }) });
}

async function odaktaMi(alan: Locator): Promise<boolean> {
  return alan.evaluate((el) => el === document.activeElement);
}

/**
 * Kapanıştan sonra odağın yerleştiği öğe. Tarayıcı kapanışta odağı kendisi pencereyi açan öğeye geri verir; panelin
 * `close` işleyicisi olaydan sonra (kuyruktan) odağı taşır. Bu yüzden önce olay kuyruğunun boşalması beklenir, yoksa
 * kontrol tarayıcının ara durumunu görüp yanlışlıkla geçebilir (0017 review 2 R2-2 mutasyon kontrolü).
 */
async function kapanistanSonraOdakta(page: Page, alan: Locator): Promise<boolean> {
  await page.evaluate(() => new Promise((r) => setTimeout(r, 100)));
  return odaktaMi(alan);
}

async function axeIhlalleri(page: Page) {
  const sonuc = await new AxeBuilder({ page }).withTags(wcag21aa).analyze();
  return sonuc.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`);
}

/** + ile pencereyi açar, adı kaydeder ve gösterilen anahtarı döndürür (pencere anahtar görünümünde kalır). */
async function kaynakEkle(page: Page, ad: string): Promise<string> {
  await arti(page).click();
  await adAlani(page).fill(ad);
  await kaydet(page).click();
  await expect(anahtarAlani(page)).toBeVisible();
  const anahtar = await anahtarAlani(page).inputValue();
  expect(anahtar).toMatch(ANAHTAR);
  return anahtar;
}

async function kapat(page: Page) {
  await pencere(page).getByRole("button", { name: "Kapat", exact: true }).last().click();
  await expect(pencere(page)).toHaveCount(0);
}

/** Satırdaki işlemi onay penceresinde onaylar. */
async function onayla(page: Page, ad: string, islem: "Anahtarı yenile" | "Anahtarı iptal et") {
  await satir(page, ad).getByRole("button", { name: `${ad}: ${islem}` }).click();
  await expect(pencere(page)).toBeVisible();
  await pencere(page).getByRole("button", { name: islem, exact: true }).click();
}

/** Kayıt kuyruktan sonra yazılır: saklanan ServiceName beklenir. */
async function kayitServisiniBekle(message: string, servis: string) {
  await expect.poll(() => kaydinServisi(message), { timeout: 20_000 }).toBe(servis);
}

test("AC-1 menüde İzlenen uygulamalar'dan sonra; boş liste; okuma hatasında yeniden dene; oturumsuz giriş ekranına", async ({ page, context }) => {
  await page.goto(appUrl(EKRAN));
  await expect(page).toHaveURL((url) => url.pathname === "/giris" && url.searchParams.get("returnTo") === EKRAN);

  await girisYap(page, EKRAN);
  const menu = page.getByRole("navigation", { name: "Ana menü" }).getByRole("link");
  const adlar = await menu.allTextContents();
  expect(adlar.indexOf("Log kaynakları"), "İzlenen uygulamalar'dan hemen sonra").toBe(adlar.indexOf("İzlenen uygulamalar") + 1);
  await expect(page.getByRole("heading", { level: 1, name: "Log kaynakları" })).toBeVisible();
  await expect(page.getByRole("status").filter({ hasText: "Henüz log kaynağı yok" })).toBeVisible();

  await sql("ALTER TABLE log_sources RENAME TO log_sources_e2e_ariza");
  try {
    await page.reload();
    await expect(page.getByRole("main").getByRole("alert")).toContainText("Log kaynakları şu anda okunamıyor.");
  } finally {
    await sql("ALTER TABLE log_sources_e2e_ariza RENAME TO log_sources");
  }
  const ad = yeniServisAdi();
  await aktarilmisKaynakEkle(ad);
  await page.getByRole("button", { name: "Yeniden dene" }).click();
  await expect(satir(page, ad)).toBeVisible();

  await context.clearCookies();
  await page.goto(appUrl(EKRAN));
  await expect(page).toHaveURL((url) => url.pathname === "/giris");
});

test("AC-2 AC-4 AC-7 AC-9 eklenen kaynağın anahtarı bir kez gösterilir, onunla gönderilen log kaynağın adıyla saklanır", async ({ page }) => {
  const ad = yeniServisAdi();
  const panelLogu = readFileSync(process.env.E2E_WEB_LOG!, "utf8").length;
  await girisYap(page, EKRAN);

  const anahtar = await kaynakEkle(page, `  ${ad}  `);
  await expect(pencere(page)).toContainText(UYARI);
  await expect(pencere(page)).toContainText(ad);
  await expect(pencere(page).getByRole("button", { name: "Kopyala" })).toBeVisible();
  await expect(anahtarAlani(page)).toHaveAttribute("readonly", "");
  await kapat(page);

  const k = satir(page, ad);
  await expect(k, "boşluklar kırpılarak saklanır").toBeVisible();
  await expect(k).toContainText("Aktif");
  await expect(k).toContainText("Ekleyen");
  await expect(k).toContainText("E2E Kullanıcısı");
  // AC-7: anahtarı son üreten ve zamanı.
  await expect(k.getByText("Anahtarı son üreten")).toBeVisible();
  await expect(k.locator("dd").nth(1)).toContainText("E2E Kullanıcısı");
  await expect(k.locator("dd time")).toHaveCount(2);
  await expect(page.getByRole("main")).not.toContainText(anahtar);

  // Pencere yeniden açılınca ya da sayfa yenilenince anahtar görünmez.
  await arti(page).click();
  await expect(adAlani(page)).toHaveValue("");
  await expect(pencere(page)).not.toContainText(anahtar);
  await pencere(page).getByRole("button", { name: "Vazgeç" }).click();
  await page.reload();
  expect(await page.content()).not.toContain(anahtar);

  // AC-4: gövdede başka ad gönderilse de kayıt kaynağın adıyla saklanır.
  const mesaj = `anahtarla-${ad}`;
  expect(await anahtarlaGonder(anahtar, mesaj, "baska-servis")).toBe(202);
  await kayitServisiniBekle(mesaj, ad);

  // AC-9: anahtar log içeriğinde geçerse maskelenir; panel süreç çıktısında ham anahtar yoktur.
  const sizan = `sizan-${ad} ${anahtar}`;
  expect(await anahtarlaGonder(anahtar, sizan)).toBe(202);
  await expect.poll(() => sql(`SELECT count(*) FROM log_entries WHERE message LIKE ${"'sizan-" + ad + "%'"}`), { timeout: 20_000 }).toBe("1");
  expect(await sql(`SELECT message FROM log_entries WHERE message LIKE ${"'sizan-" + ad + "%'"}`)).not.toContain(anahtar);
  expect(readFileSync(process.env.E2E_WEB_LOG!, "utf8").slice(panelLogu)).not.toContain(anahtar);
});

test("AC-3 geçersiz, AIHub'ın kendi adı ve zaten kaynak olan ServiceName alan yanında reddedilir; 200 kabul; genel hata", async ({ page }) => {
  const mevcut = yeniServisAdi();
  await aktarilmisKaynakEkle(mevcut);
  await girisYap(page, EKRAN);
  await arti(page).click();

  const durumlar: [string, string][] = [
    ["   ", "ServiceName boş olamaz."],
    ["a".repeat(201), "200"],
    ["AIHub.Api", "AIHub"],
    ["AIHub.Panel", "AIHub"],
    [mevcut, "Bu ServiceName zaten bir log kaynağı."],
  ];
  for (const [deger, hata] of durumlar) {
    await expect(kaydet(page)).toHaveText("Kaydet");
    await adAlani(page).fill(deger);
    await kaydet(page).click();
    await expect(adAlani(page), deger.slice(0, 20)).toHaveAttribute("aria-invalid", "true");
    await expect(pencere(page).locator("#kaynak-serviceName-hata")).toContainText(hata);
    await expect(adAlani(page), "değer korunur").toHaveValue(deger);
    await expect(anahtarAlani(page)).toHaveCount(0);
  }
  expect(await sql("SELECT count(*) FROM log_sources"), "kaynak eklenmez").toBe("1");
  expect(await sql("SELECT count(*) FROM service_api_keys"), "anahtar üretilmez").toBe("0");

  // Sistem yanıt vermezken genel hata; pencere açık, değer korunur.
  const ad = yeniServisAdi();
  await sql("ALTER TABLE log_sources RENAME TO log_sources_e2e_ariza");
  try {
    await adAlani(page).fill(ad);
    await kaydet(page).click();
    await expect(pencere(page).getByRole("alert")).toHaveText(GENEL_HATA);
    await expect(adAlani(page)).toHaveValue(ad);
  } finally {
    await sql("ALTER TABLE log_sources_e2e_ariza RENAME TO log_sources");
  }

  const sinirda = `${ad}-${"b".repeat(200 - ad.length - 1)}`;
  expect(sinirda).toHaveLength(200);
  await adAlani(page).fill(sinirda);
  await kaydet(page).click();
  await expect(anahtarAlani(page)).toHaveValue(ANAHTAR);
  await kapat(page);
  await expect(satir(page, sinirda)).toContainText("Aktif");
});

test("AC-5 yenile: Vazgeç anahtarı değiştirmez; onayda yeni anahtar bir kez, eski anahtar yetkisiz, yenisi kabul", async ({ page }) => {
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);
  const eski = await kaynakEkle(page, ad);
  await kapat(page);

  await satir(page, ad).getByRole("button", { name: `${ad}: Anahtarı yenile` }).click();
  await expect(pencere(page)).toContainText("log gönderemez");
  await pencere(page).getByRole("button", { name: "Vazgeç" }).click();
  await expect(pencere(page)).toHaveCount(0);
  expect(await anahtarlaGonder(eski, `vazgec-${ad}`)).toBe(202);

  await onayla(page, ad, "Anahtarı yenile");
  await expect(anahtarAlani(page)).toHaveValue(ANAHTAR);
  const yeni = await anahtarAlani(page).inputValue();
  expect(yeni).not.toBe(eski);
  await expect(pencere(page)).toContainText(UYARI);
  await kapat(page);
  await expect(page.getByRole("main")).not.toContainText(yeni);

  expect(await anahtarlaGonder(eski, `eski-${ad}`), "eski anahtar").toBe(401);
  expect(await anahtarlaGonder(yeni, `yeni-${ad}`), "yeni anahtar").toBe(202);
  await kayitServisiniBekle(`yeni-${ad}`, ad);
  expect(await kaydinServisi(`eski-${ad}`), "eski anahtarla kayıt oluşmaz").toBe("");
});

test("AC-6 iptal: satır İptal edildi, anahtar yetkisiz; iptal edilmiş kaynakta yenile yeni aktif anahtar üretir", async ({ page }) => {
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);
  const anahtar = await kaynakEkle(page, ad);
  await kapat(page);

  await onayla(page, ad, "Anahtarı iptal et");
  await expect(pencere(page)).toHaveCount(0);
  await expect(page.getByRole("main").locator("[aria-live=polite]").filter({ hasText: `${ad} anahtarı iptal edildi.` })).toHaveCount(1);
  const k = satir(page, ad);
  await expect(k).toContainText("İptal edildi");
  await expect(k.getByText("Anahtarı iptal eden")).toBeVisible();
  await expect(k.getByRole("button", { name: `${ad}: Anahtarı iptal et` })).toHaveCount(0);
  expect(await anahtarlaGonder(anahtar, `iptal-${ad}`)).toBe(401);
  expect(await kaydinServisi(`iptal-${ad}`)).toBe("");

  // Review 1 N-1: iptal edilmiş kaynakta yenileme onayı, olmayan bir anahtarın iptalinden söz etmez.
  await k.getByRole("button", { name: `${ad}: Anahtarı yenile` }).click();
  await expect(pencere(page)).toContainText("Bu kaynağın aktif anahtarı yok.");
  await expect(pencere(page)).not.toContainText("Mevcut anahtar hemen iptal olur");
  await pencere(page).getByRole("button", { name: "Vazgeç" }).click();
  await expect(pencere(page)).toHaveCount(0);

  await onayla(page, ad, "Anahtarı yenile");
  const yeni = await anahtarAlani(page).inputValue();
  await kapat(page);
  await expect(k).toContainText("Aktif");
  expect(await anahtarlaGonder(yeni, `yeniden-${ad}`)).toBe(202);
});

test("AC-6 onayda sistem yanıt vermezse pencere açık kalır, genel hata görünür, anahtar değişmez", async ({ page }) => {
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);
  const anahtar = await kaynakEkle(page, ad);
  await kapat(page);

  await sql("ALTER TABLE log_sources RENAME TO log_sources_e2e_ariza");
  try {
    await onayla(page, ad, "Anahtarı iptal et");
    await expect(pencere(page).getByRole("alert")).toHaveText(GENEL_HATA);
    await expect(pencere(page)).toBeVisible();
  } finally {
    await sql("ALTER TABLE log_sources_e2e_ariza RENAME TO log_sources");
  }
  expect(await anahtarlaGonder(anahtar, `hata-${ad}`)).toBe(202);
});

test("AC-8 elle oluşturulmuş anahtarlar: ekleyen Sistem; iptal ikisini de, yenile ikisini kapatıp tek anahtar üretir", async ({ page }) => {
  const ad = yeniServisAdi();
  await aktarilmisKaynakEkle(ad);
  const [a1, a2] = [await elleAnahtarEkle(ad), await elleAnahtarEkle(ad)];
  expect(await anahtarlaGonder(a1, `a1-${ad}`)).toBe(202);
  await girisYap(page, EKRAN);
  const k = satir(page, ad);
  await expect(k).toContainText("Sistem");
  await expect(k).toContainText("Aktif");

  await onayla(page, ad, "Anahtarı yenile");
  const yeni = await anahtarAlani(page).inputValue();
  await kapat(page);
  expect(await anahtarlaGonder(a1, `a1-sonra-${ad}`)).toBe(401);
  expect(await anahtarlaGonder(a2, `a2-sonra-${ad}`)).toBe(401);
  expect(await anahtarlaGonder(yeni, `yeni-${ad}`)).toBe(202);
  expect(await sql(`SELECT count(*) FROM service_api_keys WHERE service_name = '${ad}' AND revoked_at IS NULL`), "tek aktif anahtar").toBe("1");

  // İptal, o ServiceName'in bütün aktif anahtarlarını kapatır.
  const b = await elleAnahtarEkle(ad);
  await onayla(page, ad, "Anahtarı iptal et");
  await expect(k).toContainText("İptal edildi");
  expect(await anahtarlaGonder(yeni, `y-iptal-${ad}`)).toBe(401);
  expect(await anahtarlaGonder(b, `b-iptal-${ad}`)).toBe(401);
});

test("AC-9 servis API anahtarıyla kaynak uçları yetkisiz; ekran oturumsuz açılmaz", async () => {
  const ad = yeniServisAdi();
  await aktarilmisKaynakEkle(ad);
  const anahtar = await elleAnahtarEkle(ad);
  const id = await sql(`SELECT id FROM log_sources WHERE service_name = '${ad}'`);
  const api = (yol: string) => new URL(yol, process.env.E2E_API_URL);
  for (const [method, yol] of [
    ["GET", "/api/log-sources"],
    ["POST", "/api/log-sources"],
    ["POST", `/api/log-sources/${id}/key`],
    ["DELETE", `/api/log-sources/${id}/key`],
  ] as const) {
    for (const baslik of [{}, { "X-Api-Key": anahtar }] as Record<string, string>[]) {
      const yanit = await fetch(api(yol), { method, headers: { "Content-Type": "application/json", ...baslik }, body: method === "POST" ? JSON.stringify({ serviceName: `x-${ad}` }) : undefined });
      expect(yanit.status, `${method} ${yol}`).toBe(401);
      expect(await yanit.text()).not.toContain(anahtar);
    }
  }
  expect(await sql("SELECT count(*) FROM log_sources")).toBe("1");
  expect(await anahtarlaGonder(anahtar, `hala-${ad}`), "anahtar değişmedi").toBe(202);
});

test("AC-10 yalnızca klavye: odak pencerede kalır ve açan düğmeye döner; Kopyalandı/Kopyalanamadı duyurulur; axe açık/koyu; 320 px", async ({ page, context }) => {
  await context.grantPermissions(["clipboard-read", "clipboard-write"]);
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);

  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `boş liste, ${tema}`).toEqual([]);
  }

  // Ana içerikte ilk odak durağı + düğmesidir.
  await page.getByRole("link", { name: "İçeriğe geç" }).focus();
  let ilkDurak = "";
  for (let i = 0; i < 30 && !ilkDurak; i++) {
    await page.keyboard.press("Tab");
    ilkDurak = await page.evaluate(() => {
      const el = document.activeElement;
      return el && el.closest("main") ? `${el.tagName} ${el.getAttribute("aria-label") ?? el.textContent?.trim()}` : "";
    });
  }
  expect(ilkDurak).toBe("BUTTON Log kaynağı ekle");
  await page.keyboard.press("Enter");
  await expect(pencere(page)).toBeVisible();
  expect(await odaktaMi(adAlani(page)), "açılınca odak ServiceName'de").toBe(true);
  for (let i = 0; i < 6; i++) {
    await page.keyboard.press("Tab");
    expect(await pencere(page).evaluate((d) => d.contains(document.activeElement)), `Tab ${i + 1}: odak pencerede`).toBe(true);
  }
  await adAlani(page).focus();
  await page.keyboard.press("Shift+Tab");
  await page.keyboard.press("Shift+Tab");
  expect(await odaktaMi(kaydet(page)), "Shift+Tab ilk öğeden son öğeye döner").toBe(true);

  // Alan hatası alana bağlı ve odak alanda.
  await adAlani(page).focus();
  await page.keyboard.type("AIHub.Api");
  await page.keyboard.press("Enter");
  await expect(adAlani(page)).toHaveAttribute("aria-invalid", "true");
  await expect(adAlani(page)).toHaveAttribute("aria-describedby", /kaynak-serviceName-hata/);
  await expect.poll(() => odaktaMi(adAlani(page))).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `alan hatası, ${tema}`).toEqual([]);
  }

  await page.keyboard.press("Control+A");
  await page.keyboard.type(ad);
  await page.keyboard.press("Enter");
  await expect(anahtarAlani(page)).toBeVisible();
  await expect.poll(() => odaktaMi(anahtarAlani(page)), { message: "anahtar görünümünde odak anahtar alanında" }).toBe(true);
  const anahtar = await anahtarAlani(page).inputValue();
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `anahtar görünümü, ${tema}`).toEqual([]);
  }

  // Kopyala: başarı duyurulur ve panoya anahtar yazılır.
  await page.keyboard.press("Tab");
  expect(await odaktaMi(pencere(page).getByRole("button", { name: "Kopyala" }))).toBe(true);
  await page.keyboard.press("Enter");
  await expect(pencere(page).locator("[aria-live=polite]")).toHaveText("Kopyalandı");
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(anahtar);

  // Esc anahtar görünümünde "Kapat" gibi davranır; odak + düğmesine döner.
  await page.keyboard.press("Escape");
  await expect(pencere(page)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, arti(page)), "kapanınca odak + düğmesinde").toBe(true);

  // Onay penceresi: açılınca odak "Vazgeç"te; Esc kapatır ve odak açan düğmeye döner.
  const yenile = satir(page, ad).getByRole("button", { name: `${ad}: Anahtarı yenile` });
  await yenile.focus();
  await page.keyboard.press("Enter");
  await expect(pencere(page)).toBeVisible();
  await expect.poll(() => odaktaMi(pencere(page).getByRole("button", { name: "Vazgeç" })), { message: "onay açılınca odak Vazgeç'te" }).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `onay penceresi, ${tema}`).toEqual([]);
  }
  await page.keyboard.press("Escape");
  await expect(pencere(page)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, yenile), "onay kapanınca odak açan düğmede").toBe(true);

  // İptal: açan düğme artık yoksa odak aynı satırın "Anahtarı yenile" düğmesine döner.
  await satir(page, ad).getByRole("button", { name: `${ad}: Anahtarı iptal et` }).focus();
  await page.keyboard.press("Enter");
  await page.keyboard.press("Tab");
  await page.keyboard.press("Enter");
  await expect(satir(page, ad)).toContainText("İptal edildi");
  await expect(satir(page, ad).getByRole("button", { name: `${ad}: Anahtarı iptal et` })).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, yenile), "iptalden sonra odak satırdaki yenile düğmesinde").toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `dolu liste ve iptal mesajı, ${tema}`).toEqual([]);
  }

  // Kopyalanamadı: pano yazımı reddedilir; mesaj duyurulur, anahtar alanı seçili kalır.
  await page.addInitScript(() => {
    Object.defineProperty(navigator.clipboard, "writeText", { value: () => Promise.reject(new Error("izin yok")) });
  });
  await page.reload();
  await yenile.click();
  await pencere(page).getByRole("button", { name: "Anahtarı yenile", exact: true }).click();
  await expect(anahtarAlani(page)).toBeVisible();
  await pencere(page).getByRole("button", { name: "Kopyala" }).click();
  await expect(pencere(page).locator("[aria-live=polite]")).toHaveText("Kopyalanamadı, anahtarı seçip elle kopyalayın.");
  expect(await odaktaMi(anahtarAlani(page))).toBe(true);
  expect(await anahtarAlani(page).evaluate((el: HTMLInputElement) => el.selectionEnd! - el.selectionStart!)).toBe(52);

  // 320 px: sayfa ve pencere taşmaz.
  await page.setViewportSize({ width: 320, height: 700 });
  const kutu = (await pencere(page).boundingBox())!;
  expect(kutu.x).toBeGreaterThanOrEqual(0);
  expect(kutu.x + kutu.width, "pencere sağda taşmaz").toBeLessThanOrEqual(320);
  for (const oge of [anahtarAlani(page), pencere(page).getByRole("button", { name: "Kopyala" }), pencere(page).getByRole("button", { name: "Kapat", exact: true }).last()]) {
    const b = (await oge.boundingBox())!;
    expect(b.x + b.width).toBeLessThanOrEqual(320);
  }
  await kapat(page);
  expect(await page.locator("main").evaluate((el) => el.scrollWidth - el.clientWidth), "içerik yatay taşmaz").toBeLessThanOrEqual(0);
});

// Review 1 F-2: işlem sürerken zorla kapanan pencerenin geç gelen iptal sonucu, bu arada açılan başka bir satırın
// penceresini kapatmaz; iptal yine de gerçekleşir. İstek, tablo kilidiyle yavaşlatılır.
test("review 1 F-2 zorla kapanan pencerenin geç gelen iptal sonucu sonra açılan pencereye dokunmaz", async ({ page }) => {
  const [a, b] = [yeniServisAdi(), yeniServisAdi()];
  for (const ad of [a, b]) {
    await aktarilmisKaynakEkle(ad);
    await elleAnahtarEkle(ad);
  }
  await girisYap(page, EKRAN);
  await expect(satir(page, b)).toBeVisible();

  const kilit = sqlInBackground("BEGIN; LOCK TABLE log_sources IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(4); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'log_sources' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");
  await onayla(page, a, "Anahtarı iptal et");
  await expect(pencere(page).getByRole("button", { name: "İşleniyor…" })).toBeVisible();
  // Zorla kapanış (ör. Esc'ye iki kez basma; tarayıcı ikinci kapanma isteğini engellemeye izin vermez).
  await page.evaluate(() => document.querySelector("dialog")!.close());
  await expect(pencere(page)).toHaveCount(0);

  await satir(page, b).getByRole("button", { name: `${b}: Anahtarı yenile` }).click();
  await expect(pencere(page)).toContainText(`${b} için yeni anahtar üretilsin mi?`);
  await kilit;

  await expect(satir(page, a), "A'nın iptali gerçekleşir").toContainText("İptal edildi", { timeout: 15_000 });
  await expect(pencere(page), "B'nin penceresi açık kalır").toContainText(`${b} için yeni anahtar üretilsin mi?`);
  await expect(page.getByRole("main").locator("[aria-live=polite]").filter({ hasText: `${a} anahtarı iptal edildi.` })).toHaveCount(0);
});

// Review 2 R2-2 ve R2-3: yenileme sürerken pencere zorla kapanırsa, gelen anahtar kaybolmaz: pencere yeniden açılır, anahtar
// bir kez gösterilir ve odak anahtar alanındadır; kapanınca odak açan satırın "Anahtarı yenile" düğmesine döner.
test("review 2 R2-2 zorla kapanan pencereye geç gelen anahtar pencereyi yeniden açar; kapanınca odak satıra döner", async ({ page }) => {
  const ad = yeniServisAdi();
  await aktarilmisKaynakEkle(ad);
  const eski = await elleAnahtarEkle(ad);
  await girisYap(page, EKRAN);
  await expect(satir(page, ad)).toBeVisible();

  const kilit = sqlInBackground("BEGIN; LOCK TABLE log_sources IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(4); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'log_sources' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");
  await onayla(page, ad, "Anahtarı yenile");
  await expect(pencere(page).getByRole("button", { name: "İşleniyor…" })).toBeVisible();
  await page.evaluate(() => document.querySelector("dialog")!.close());
  await expect(pencere(page)).toHaveCount(0);
  await kilit;

  await expect(anahtarAlani(page), "pencere yeniden açılır ve anahtarı gösterir").toHaveValue(ANAHTAR, { timeout: 15_000 });
  await expect.poll(() => odaktaMi(anahtarAlani(page)), { message: "odak anahtar alanında" }).toBe(true);
  const yeni = await anahtarAlani(page).inputValue();
  expect(await anahtarlaGonder(eski, `eski-${ad}`)).toBe(401);
  expect(await anahtarlaGonder(yeni, `yeni-${ad}`)).toBe(202);

  await kapat(page);
  const yenile = satir(page, ad).getByRole("button", { name: `${ad}: Anahtarı yenile` });
  expect(await kapanistanSonraOdakta(page, yenile), "kapanınca odak açan satırın yenile düğmesinde").toBe(true);
});

// Review 1 N-2: ortak pencere kabuğu, pencere yeniden açıldıktan sonra gelen eski `close` olayını yok sayar (tarayıcı
// olayı kuyruktan, kapanıştan sonra iletir). Olay açık pencereye doğrudan gönderilerek deterministik üretilir.
test("review 1 N-2 açık pencereye gelen eski close olayı içeriği silmez", async ({ page }) => {
  await girisYap(page, EKRAN);
  await arti(page).click();
  await expect(adAlani(page)).toBeVisible();
  await page.evaluate(() => document.querySelector("dialog")!.dispatchEvent(new Event("close")));
  await expect(pencere(page)).toBeVisible();
  await expect(adAlani(page)).toBeVisible();
  await adAlani(page).fill(yeniServisAdi());
  await kaydet(page).click();
  await expect(anahtarAlani(page)).toHaveValue(ANAHTAR);
});

// --- Spec 0018: ilk bağlantı kaydı ve son log alınma ---------------------------------------------------------------

function sonAlinma(page: Page, ad: string) {
  return satir(page, ad).locator("dt", { hasText: "Son log alınma" }).locator("xpath=following-sibling::dd[1]");
}

/** "Son log alınma" bir değer gösterene kadar sayfayı yeniler: ekran kendiliğinden yenilenmez (0017 E-6). */
async function sonAlinmaDoluncaBekle(page: Page, ad: string) {
  await expect
    .poll(
      async () => {
        await page.reload();
        return (await sonAlinma(page, ad).textContent())?.trim();
      },
      { timeout: 20_000, message: "Son log alınma dolmadı" },
    )
    .not.toBe("Henüz log gelmedi");
}

// Spec 0018, AC-1: bağlantı kaydı Loglar ekranında diğer kayıtlar gibi görünür; AIHub.Api adına, Info seviyesinde.
test("0018 AC-1 ilk gönderimden sonra bağlantı kaydı Loglar ekranında AIHub.Api ve Info ile görünür", async ({ page }) => {
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);
  const anahtar = await kaynakEkle(page, ad);
  await kapat(page);
  expect(await anahtarlaGonder(anahtar, `ilk-${ad}`)).toBe(202);

  const mesaj = `${ad} uygulaması API anahtarıyla bağlandı.`;
  await expect
    .poll(
      async () => {
        await page.goto(appUrl("/logs?service=AIHub.Api&level=Info"));
        return page.locator("tbody tr").filter({ hasText: mesaj }).count();
      },
      { timeout: 20_000, message: "bağlantı kaydı Loglar ekranında görünmedi" },
    )
    .toBe(1);
  const satirMetni = await page.locator("tbody tr").filter({ hasText: mesaj }).textContent();
  expect(satirMetni).toContain("AIHub.Api");
  expect(satirMetni).toContain("Info");
  expect(satirMetni).not.toContain(anahtar.slice(4, 12));
});

// Spec 0018, AC-4: "Son log alınma" dakika hassasiyetinde; hiç log yoksa "Henüz log gelmedi"; iptalden sonra korunur.
test("0018 AC-4 Son log alınma: önce Henüz log gelmedi, gönderimden sonra dakika hassasiyetinde zaman, iptalden sonra korunur", async ({ page }) => {
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);
  const anahtar = await kaynakEkle(page, ad);
  await kapat(page);
  await expect(sonAlinma(page, ad)).toHaveText("Henüz log gelmedi");

  expect(await anahtarlaGonder(anahtar, `son-${ad}`)).toBe(202);
  await sonAlinmaDoluncaBekle(page, ad);
  const deger = (await sonAlinma(page, ad).textContent())!.trim();
  // gün.ay.yıl saat:dakika ve saat dilimi; saniye yok.
  expect(deger).toMatch(/^\d{2}\.\d{2}\.\d{4} \d{2}:\d{2} \S+/);
  expect(deger).not.toMatch(/\d{2}:\d{2}:\d{2}/);
  const iso = await sonAlinma(page, ad).locator("time").getAttribute("datetime");
  expect(Math.abs(Date.now() - Date.parse(iso!)), "gönderim zamanına yakın").toBeLessThan(60_000);

  await onayla(page, ad, "Anahtarı iptal et");
  await expect(satir(page, ad)).toContainText("İptal edildi");
  await page.reload();
  await expect(sonAlinma(page, ad)).toHaveText(deger);
});

// Spec 0018, AC-6: "Son log alınma" alanı açık/koyu temada axe ihlali üretmez ve 320 px'te taşmaz.
test("0018 AC-6 Son log alınma alanı açık/koyu temada axe temiz, 320 px'te taşmaz", async ({ page }) => {
  const [dolu, bos] = [yeniServisAdi(), yeniServisAdi()];
  await girisYap(page, EKRAN);
  const anahtar = await kaynakEkle(page, dolu);
  await kapat(page);
  await kaynakEkle(page, bos);
  await kapat(page);
  expect(await anahtarlaGonder(anahtar, `axe-${dolu}`)).toBe(202);
  await sonAlinmaDoluncaBekle(page, dolu);
  await expect(sonAlinma(page, bos)).toHaveText("Henüz log gelmedi");

  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `son log alınma, ${tema}`).toEqual([]);
  }

  await page.setViewportSize({ width: 320, height: 800 });
  expect(await page.locator("main").evaluate((el) => el.scrollWidth - el.clientWidth), "içerik yatay taşmaz").toBeLessThanOrEqual(0);
  const kutu = (await sonAlinma(page, dolu).boundingBox())!;
  expect(kutu.x + kutu.width, "değer sağda taşmaz").toBeLessThanOrEqual(320);
});
