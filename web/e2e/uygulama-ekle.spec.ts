import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Locator, type Page } from "@playwright/test";
import { appUrl, ayaktaSatiri, girisFormunuDoldur, girisYap, izlemeBolumu, izlemeleriTemizle, saglikAdresi, saglikAyarla, sql, uygulamaOgesi, yeniServisAdi } from "./seed";

// Spec 0015 — "Uygulama ekle" ekranı: üst menüdeki bağlantı, ekleme, reddedilen ekleme, klavye ve ekran okuyucu.

const ADRES = "/uygulama-ekle";
const GENEL_HATA = "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.";
const wcag21aa = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

test.beforeEach(async () => {
  await izlemeleriTemizle();
});

function form(page: Page) {
  return page.getByRole("form", { name: "Uygulama ekle" });
}

function adAlani(page: Page) {
  return form(page).getByLabel("ServiceName");
}

function adresAlani(page: Page) {
  return form(page).getByLabel("Sağlık adresi");
}

function ekleDugmesi(page: Page) {
  return form(page).getByRole("button", { name: /^(Uygulama ekle|Kaydediliyor…)$/ });
}

/** Formu doldurup gönderir; önceki gönderim bitmeden doldurulmaz. */
async function ekle(page: Page, ad: string, adres: string) {
  await expect(ekleDugmesi(page)).toHaveText("Uygulama ekle");
  await adAlani(page).fill(ad);
  await adresAlani(page).fill(adres);
  await ekleDugmesi(page).click();
}

function basariMesaji(page: Page, ad: string) {
  return form(page).getByText(`${ad} izlemeye alındı.`, { exact: true });
}

/**
 * Tab sırasını belgenin başından başlatır: odak, sayfadaki ilk odaklanabilir öğe olan "İçeriğe geç" bağlantısına konur.
 * `body.focus()` bunu yapmaz: body odaklanamaz ve Chromium sıralı gezinmeyi son tıklanan yerden sürdürür (girişteki
 * düğme ya da sayfa içeriği). O zaman Tab menüyü atlar ve dolu bir dashboard'da 30 adım geri dönmeye yetmez (R-03).
 */
async function belgeninBasindanBasla(page: Page): Promise<void> {
  await page.getByRole("link", { name: "İçeriğe geç" }).focus();
}

async function odaktaMi(alan: Locator): Promise<boolean> {
  return alan.evaluate((el) => el === document.activeElement);
}

async function axeIhlalleri(page: Page) {
  const sonuc = await new AxeBuilder({ page }).withTags(wcag21aa).analyze();
  return sonuc.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`);
}

/** 0012: liste ekleyeni ve eklenme zamanını göstermez (Spec 0015, CB-2 düzeltmesi). */
async function ekleyenYok(page: Page) {
  for (const bolum of [izlemeBolumu(page, "Ayakta"), izlemeBolumu(page, "Down")]) {
    await expect(bolum).not.toContainText("E2E Kullanıcısı");
    await expect(bolum).not.toContainText("Ekleyen");
  }
}

// Spec 0015, CB-1: menüde "İzlenen uygulamalar"dan hemen sonra "Uygulama ekle"; ekranın başlığı, iki alanı, ipuçları ve
// düğmesi; ekran açılırken yükleniyor, boş ya da hata hâli yoktur ve odak taşınmaz (E-3, E-5).
test("0015 CB-1 menüdeki Uygulama ekle bağlantısı İzlenen uygulamalar'dan hemen sonra; ekran başlığı, iki alan, ipuçları ve düğme", async ({ page }) => {
  await girisYap(page, "/dashboard");
  const menu = page.getByRole("navigation", { name: "Ana menü" });
  const adlar = (await menu.getByRole("link").allTextContents()).map((s) => s.trim());
  expect(adlar.indexOf("Uygulama ekle"), `menü: ${adlar.join(", ")}`).toBe(adlar.indexOf("İzlenen uygulamalar") + 1);

  await menu.getByRole("link", { name: "Uygulama ekle" }).click();
  await expect(page).toHaveURL((url) => url.pathname === ADRES);
  await expect(page).toHaveTitle("AIHub — Uygulama ekle");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Uygulama ekle");

  await expect(form(page)).toBeVisible();
  await expect(adAlani(page)).toHaveValue("");
  await expect(adAlani(page)).toHaveAccessibleDescription("Log kayıtlarındaki ServiceName ile aynı yazılır.");
  await expect(adresAlani(page)).toHaveValue("");
  await expect(adresAlani(page)).toHaveAccessibleDescription("http:// ya da https:// ile başlayan tam adres.");
  await expect(ekleDugmesi(page)).toHaveText("Uygulama ekle");
  await expect(ekleDugmesi(page)).toBeEnabled();
  await expect(page.getByRole("main").getByRole("textbox")).toHaveCount(2);
  // Sayfa geçişinde Next.js'in duyurucusu da alert rolündedir; formda mesaj yoktur.
  await expect(form(page).getByRole("alert")).toHaveCount(0);
  await expect(page.getByText(/izlemeye alındı/)).toHaveCount(0);
  expect(await form(page).evaluate((el) => el.contains(document.activeElement)), "açılışta odak forma taşınmaz").toBe(false);
});

// Spec 0015, CB-1 ve PB-3: oturumsuz kullanıcı menüyü ve ekranı göremez, giriş ekranına yönlenir; girişten sonra
// ekrana döner.
test("0015 CB-1 oturumsuz kullanıcı ekranı göremez, girişe yönlenir ve girişten sonra ekrana döner", async ({ page }) => {
  await page.goto(appUrl(ADRES));
  await expect(page).toHaveURL((url) => url.pathname === "/giris" && url.searchParams.get("returnTo") === ADRES);
  await expect(page.getByRole("link", { name: "Uygulama ekle" })).toHaveCount(0);
  await expect(page.getByRole("form", { name: "Uygulama ekle" })).toHaveCount(0);

  await girisFormunuDoldur(page);
  await expect(page).toHaveURL((url) => url.pathname === ADRES);
  await expect(form(page)).toBeVisible();
});

// Spec 0015, CB-2: kaydedilirken "Kaydediliyor…" ve ikinci kez seçilemez; ardından aynı ekranda mesaj, "İzlenen
// uygulamalar" bağlantısı, boş alanlar; arka arkaya ikinci ekleme önceki mesajı kaldırır (E-4); uygulamalar listede
// Bilinmiyor durumuyla Ayakta bölümünde, ekleyen yazmadan görünür.
test("0015 CB-2 ekleme: Kaydediliyor…, '<ad> izlemeye alındı.', İzlenen uygulamalar bağlantısı, alanlar boş; ikinci ekleme önceki mesajı kaldırır; listede Bilinmiyor", async ({ page }) => {
  const ilk = yeniServisAdi();
  const ikinci = yeniServisAdi();
  // İlk denetimler zaman aşımına düşer: durum bir süre Bilinmiyor kalır.
  await saglikAyarla(`/${ilk}`, 200, 5_000);
  await saglikAyarla(`/${ikinci}`, 200, 5_000);
  await girisYap(page, ADRES);

  // Gönderim (server action) tarayıcıdan ekranın adresine POST'tur; yavaşlatılır ki kaydediliyor hâli görülsün.
  let bekleyen = 0;
  await page.route((url) => url.pathname === ADRES, async (route) => {
    if (route.request().method() === "POST") {
      bekleyen++;
      await new Promise((r) => setTimeout(r, 1_500));
    }
    await route.continue();
  });
  await ekle(page, ilk, saglikAdresi(`/${ilk}`));
  await expect(ekleDugmesi(page)).toHaveText("Kaydediliyor…");
  await expect(ekleDugmesi(page)).toBeDisabled();
  await ekleDugmesi(page).click({ force: true });

  await expect(basariMesaji(page, ilk)).toBeVisible();
  expect(bekleyen, "ikinci seçim gönderim yapmaz").toBe(1);
  await page.unroute((url) => url.pathname === ADRES);
  await expect(page).toHaveURL((url) => url.pathname === ADRES);
  await expect(form(page).getByRole("link", { name: "İzlenen uygulamalar" })).toHaveAttribute("href", "/izlenen-uygulamalar");
  await expect(adAlani(page)).toHaveValue("");
  await expect(adresAlani(page)).toHaveValue("");
  await expect(ekleDugmesi(page)).toHaveText("Uygulama ekle");

  await ekle(page, ikinci, saglikAdresi(`/${ikinci}`));
  await expect(basariMesaji(page, ikinci)).toBeVisible();
  await expect(basariMesaji(page, ilk)).toHaveCount(0);

  await form(page).getByRole("link", { name: "İzlenen uygulamalar" }).click();
  await expect(page).toHaveURL((url) => url.pathname === "/izlenen-uygulamalar");
  for (const ad of [ilk, ikinci]) {
    await expect(ayaktaSatiri(page, ad)).toHaveCount(1);
    await expect(ayaktaSatiri(page, ad).getByRole("cell").first()).toHaveText("Bilinmiyor");
  }
  await ekleyenYok(page);
});

// Spec 0015, CB-3: geçersiz ServiceName, kural dışı adresler ve zaten izlenen ServiceName alan yanında reddedilir;
// girilen değerler alanlarda kalır (E-2), önceki başarı mesajı kalkar (E-4), uygulama eklenmez.
test("0015 CB-3 geçersiz ServiceName ve kural dışı adresler alan yanında; aynı ServiceName; değerler korunur, uygulama eklenmez", async ({ page }) => {
  const ad = yeniServisAdi();
  await saglikAyarla(`/${ad}`, 200, 5_000);
  await girisYap(page, ADRES);
  await ekle(page, ad, saglikAdresi(`/${ad}`));
  await expect(basariMesaji(page, ad)).toBeVisible();

  const reddedilenler: string[] = [];
  for (const [deneme, adres, alan, mesaj] of [
    [ad, saglikAdresi("/baska"), "ServiceName", "zaten izleniyor"],
    [yeniServisAdi(), "ftp://odeme.kurum.local/health", "Sağlık adresi", "http:// ya da https://"],
    [yeniServisAdi(), "/health", "Sağlık adresi", "http:// ya da https://"],
    [yeniServisAdi(), "http://kullanici:sifre@odeme.kurum.local/health", "Sağlık adresi", "kullanıcı adı veya şifre"],
    [yeniServisAdi(), "http://169.254.169.254/latest/meta-data", "Sağlık adresi", "engellenen"],
    ["   ", saglikAdresi("/bos-ad"), "ServiceName", "boş olamaz"],
  ] as const) {
    reddedilenler.push(deneme);
    await ekle(page, deneme, adres);
    const alanOgesi = form(page).getByLabel(alan);
    await expect(alanOgesi).toHaveAttribute("aria-invalid", "true");
    await expect(alanOgesi).toHaveAccessibleDescription(new RegExp(mesaj));
    await expect(adAlani(page)).toHaveValue(deneme);
    await expect(adresAlani(page)).toHaveValue(adres);
    await expect(page.getByText(/izlemeye alındı/)).toHaveCount(0);
  }

  await page.goto(appUrl("/izlenen-uygulamalar"));
  await expect(uygulamaOgesi(page, ad)).toHaveCount(1);
  for (const deneme of reddedilenler.slice(1)) {
    await expect(uygulamaOgesi(page, deneme)).toHaveCount(0);
  }
});

// Spec 0015, CB-3 (0005 AC-11): 200 izlenen uygulama varken eklemenin nedeni ekranda yazar; değerler korunur.
test("0015 CB-3 200 sınırında eklenemeyişin nedeni yazar, değerler korunur", async ({ page }) => {
  // Sınıra kadar olan satırlar tek seferde depoya yazılır (plan 0015 risk 4); test sonunda silinir.
  await sql(
    `INSERT INTO monitored_apps (id, service_name, health_url, status, consecutive_failures, next_check_at, created_at, created_by)
     SELECT gen_random_uuid(), 'e2e-sinir-' || i, '${saglikAdresi("/sinir")}', 'Unknown', 0, now() + interval '1 hour', now(), gen_random_uuid()
     FROM generate_series(1, 200) AS i`,
  );
  try {
    const ad = yeniServisAdi();
    const adres = saglikAdresi(`/${ad}`);
    await girisYap(page, ADRES);
    await ekle(page, ad, adres);

    const neden = page.getByRole("alert").filter({ hasText: "En fazla 200 uygulama izlenebilir." });
    await expect(neden).toBeVisible();
    // Alan hatası yok: odak ServiceName alanına gider (E-3; plan 0015 risk 3; review 1, F-4).
    await expect.poll(() => odaktaMi(adAlani(page)), { message: "200 sınırında odak ServiceName alanında" }).toBe(true);
    await expect(adAlani(page)).toHaveValue(ad);
    await expect(adresAlani(page)).toHaveValue(adres);
    await expect(page.getByText(/izlemeye alındı/)).toHaveCount(0);
    expect(await sql(`SELECT count(*) FROM monitored_apps WHERE service_name = '${ad}'`)).toBe("0");
  } finally {
    await izlemeleriTemizle();
  }
});

// Spec 0015, CB-3: ekleme o an yapılamıyorsa genel mesaj; değerler korunur. Sistemi "yanıt vermiyor" hâline getirmek
// için dashboard AC-8'deki yol izlenir: tablo geçici olarak yeniden adlandırılır.
test("0015 CB-3 sistem yanıt vermezken genel hata, değerler korunur", async ({ page }) => {
  const ad = yeniServisAdi();
  const adres = saglikAdresi(`/${ad}`);
  await girisYap(page, ADRES);

  await sql("ALTER TABLE monitored_apps RENAME TO monitored_apps_e2e_ariza");
  try {
    await ekle(page, ad, adres);
    const hata = form(page).getByRole("alert").filter({ hasText: GENEL_HATA });
    await expect(hata).toBeVisible();
    // Alan hatası yok: odak ServiceName alanına gider (E-3; plan 0015 risk 3; review 1, F-4).
    await expect.poll(() => odaktaMi(adAlani(page)), { message: "genel hatada odak ServiceName alanında" }).toBe(true);
    await expect(adAlani(page)).toHaveValue(ad);
    await expect(adresAlani(page)).toHaveValue(adres);
    await expect(page.getByText(/izlemeye alındı/)).toHaveCount(0);

    // Aynı mesaj ikinci denemede de yeni bir alert olarak gelir, yani yeniden duyurulur (review 1, F-3; CB-4).
    await hata.evaluate((el) => el.setAttribute("data-ilk-deneme", ""));
    await ekleDugmesi(page).click();
    await expect(form(page).locator("[role=alert][data-ilk-deneme]")).toHaveCount(0);
    await expect(hata).toBeVisible();
  } finally {
    await sql("ALTER TABLE monitored_apps_e2e_ariza RENAME TO monitored_apps");
  }
});

// Spec 0015, CB-4: menüdeki bağlantıdan eklemenin sonuna kadar yalnızca klavye; odak başarıda ServiceName'e, hatada ilk
// hatalı alana gider (E-3); mesajlar duyurulur; açık ve koyu temada WCAG 2.1 AA ihlali yok; 320 px'te içerik taşmaz.
test("0015 CB-4 menüden eklemenin sonuna kadar yalnızca klavye; odak başarıda ServiceName'e, hatada ilk hatalı alana; mesajlar duyurulur; axe temiz; 320 px", async ({ page }) => {
  const ad = yeniServisAdi();
  await saglikAyarla(`/${ad}`, 200, 5_000);
  await girisYap(page, "/dashboard");

  const bag = page.getByRole("navigation", { name: "Ana menü" }).getByRole("link", { name: "Uygulama ekle" });
  await belgeninBasindanBasla(page);
  for (let i = 0; i < 30 && !(await odaktaMi(bag)); i++) await page.keyboard.press("Tab");
  expect(await odaktaMi(bag), "menüdeki bağlantıya Tab ile gelinir").toBe(true);
  await page.keyboard.press("Enter");
  await expect(page).toHaveURL((url) => url.pathname === ADRES);

  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `boş form, ${tema}`).toEqual([]);
  }

  // Tab: ServiceName → Sağlık adresi → düğme (ipuçları odak almaz).
  await belgeninBasindanBasla(page);
  for (let i = 0; i < 30 && !(await odaktaMi(adAlani(page))); i++) await page.keyboard.press("Tab");
  expect(await odaktaMi(adAlani(page)), "ServiceName alanına Tab ile gelinir").toBe(true);
  await page.keyboard.type(ad);
  await page.keyboard.press("Tab");
  expect(await odaktaMi(adresAlani(page))).toBe(true);
  await page.keyboard.type("ftp://odeme.kurum.local/health");
  await page.keyboard.press("Tab");
  expect(await odaktaMi(ekleDugmesi(page))).toBe(true);
  await page.keyboard.press("Enter");

  // Reddedilen ekleme: odak ilk hatalı alana; hata alana bağlı.
  await expect(adresAlani(page)).toHaveAttribute("aria-invalid", "true");
  await expect.poll(() => odaktaMi(adresAlani(page)), { message: "hatadan sonra odak ilk hatalı alanda" }).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `alan hatası, ${tema}`).toEqual([]);
  }

  // Düzeltip Enter: başarı mesajı canlı bölgede, odak ServiceName alanında.
  await page.keyboard.press("Control+A");
  await page.keyboard.type(saglikAdresi(`/${ad}`));
  await page.keyboard.press("Enter");
  const mesaj = basariMesaji(page, ad);
  await expect(mesaj).toBeVisible();
  await expect(form(page).locator("[aria-live=polite]")).toContainText(`${ad} izlemeye alındı.`);
  await expect.poll(() => odaktaMi(adAlani(page)), { message: "başarıdan sonra odak ServiceName alanında" }).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `başarılı, ${tema}`).toEqual([]);
  }

  // 200 sınırı ve genel hata mesajlarının role="alert" ile duyurulması CB-3 testlerinde sınanır.
  await page.setViewportSize({ width: 320, height: 800 });
  await page.goto(appUrl(ADRES));
  await expect(form(page)).toBeVisible();
  expect(await page.locator("main").evaluate((el) => el.scrollWidth - el.clientWidth), "ekranın içeriği yatay taşmaz").toBeLessThanOrEqual(0);
  for (const alan of [adAlani(page), adresAlani(page), ekleDugmesi(page)]) {
    const kutu = (await alan.boundingBox())!;
    expect(kutu.x).toBeGreaterThanOrEqual(0);
    expect(kutu.x + kutu.width).toBeLessThanOrEqual(320);
  }
});
