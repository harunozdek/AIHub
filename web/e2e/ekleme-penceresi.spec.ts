import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Locator, type Page } from "@playwright/test";
import { appUrl, ayaktaSatiri, downKarti, girisYap, izlemeBolumu, izlemeleriTemizle, saglikAdresi, saglikAyarla, sql, sqlInBackground, suresiDolmusOturum, uygulamaEkle, uygulamaOgesi, yeniServisAdi } from "./seed";

// Spec 0016 — "İzlenen uygulamalar" ekranında + düğmesiyle açılan ekleme penceresi. 0015'in "Uygulama ekle" ekranının
// testleri (uygulama-ekle.spec.ts) bu dosyada pencere için yeniden yazıldı (plan 0016 risk 2; Supersedes 0015 CB-1, CB-2).

const EKRAN = "/izlenen-uygulamalar";
const GENEL_HATA = "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.";
const wcag21aa = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

test.beforeEach(async () => {
  await izlemeleriTemizle();
});
// Bu dosya, boş liste bekleyen dosyalardan (erisilebilirlik, izlenen-uygulamalar) önce koşar: eklediklerini bırakmaz.
test.afterEach(async () => {
  await izlemeleriTemizle();
});

function arti(page: Page) {
  return page.getByRole("main").getByRole("button", { name: "Uygulama ekle", exact: true });
}

function pencere(page: Page) {
  return page.getByRole("dialog", { name: "Uygulama ekle" });
}

function adAlani(page: Page) {
  return pencere(page).getByLabel("ServiceName");
}

function adresAlani(page: Page) {
  return pencere(page).getByLabel("Sağlık adresi");
}

function kaydet(page: Page) {
  return pencere(page).getByRole("button", { name: /^(Kaydet|Kaydediliyor…)$/ });
}

function basariMesaji(page: Page, ad: string) {
  return page.getByRole("main").getByText(`${ad} izlemeye alındı.`, { exact: true });
}

async function odaktaMi(alan: Locator): Promise<boolean> {
  return alan.evaluate((el) => el === document.activeElement);
}

async function ac(page: Page) {
  await arti(page).click();
  await expect(pencere(page)).toBeVisible();
}

/** Pencerede formu doldurup kaydeder; önceki gönderim bitmeden doldurulmaz. */
async function kaydetIle(page: Page, ad: string, adres: string) {
  await expect(kaydet(page)).toHaveText("Kaydet");
  await adAlani(page).fill(ad);
  await adresAlani(page).fill(adres);
  await kaydet(page).click();
}

async function axeIhlalleri(page: Page) {
  const sonuc = await new AxeBuilder({ page }).withTags(wcag21aa).analyze();
  return sonuc.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`);
}

/** 0012: liste ekleyeni göstermez. */
async function ekleyenYok(page: Page) {
  for (const bolum of [izlemeBolumu(page, "Ayakta"), izlemeBolumu(page, "Down")]) {
    await expect(bolum).not.toContainText("E2E Kullanıcısı");
    await expect(bolum).not.toContainText("Ekleyen");
  }
}

/** + düğmesi başlıkla aynı satırda, sağ uçta; adı ve ipucu "Uygulama ekle"; en az 40 × 40 px (CB-2). */
async function artiBaslikSatirinda(page: Page) {
  await expect(arti(page)).toBeVisible();
  await expect(arti(page)).toHaveAttribute("title", "Uygulama ekle");
  const baslik = (await page.getByRole("heading", { level: 1, name: "İzlenen uygulamalar" }).boundingBox())!;
  const dugme = (await arti(page).boundingBox())!;
  expect(dugme.width, "genişlik").toBeGreaterThanOrEqual(40);
  expect(dugme.height, "yükseklik").toBeGreaterThanOrEqual(40);
  const ortaFark = Math.abs(dugme.y + dugme.height / 2 - (baslik.y + baslik.height / 2));
  expect(ortaFark, "başlıkla aynı satırda").toBeLessThan(dugme.height / 2);
  expect(dugme.x, "başlığın sağında").toBeGreaterThan(baslik.x + baslik.width);
  const icerikSagi = await page.locator("main").evaluate((m) => {
    const r = m.getBoundingClientRect();
    return r.right - parseFloat(getComputedStyle(m).paddingRight);
  });
  expect(dugme.x + dugme.width, "sağ uçta").toBeGreaterThanOrEqual(icerikSagi - 1);
}

/** Pencere dışında ekleme formu ya da giriş alanı yoktur (CB-2). */
async function pencereDisindaFormYok(page: Page) {
  await expect(pencere(page)).toHaveCount(0);
  await expect(page.getByRole("form", { name: "Uygulama ekle" })).toHaveCount(0);
  await expect(page.getByRole("main").getByRole("textbox")).toHaveCount(0);
  await expect(page.getByRole("main").getByRole("button", { name: /Uygulama ekle/ })).toHaveCount(1);
}

// Spec 0016, CB-1: üst menüde "Uygulama ekle" bağlantısı yok; /uygulama-ekle adresi "bulunamadı" (404).
test("0016 CB-1 menüde Uygulama ekle bağlantısı yok; /uygulama-ekle 404", async ({ page }) => {
  await girisYap(page, "/dashboard");
  const menu = page.getByRole("navigation", { name: "Ana menü" });
  await expect(menu.getByRole("link", { name: "İzlenen uygulamalar" })).toBeVisible();
  await expect(menu.getByRole("link", { name: /Uygulama ekle/ })).toHaveCount(0);

  const yanit = await page.goto(appUrl("/uygulama-ekle"));
  expect(yanit?.status()).toBe(404);
  await expect(page.getByRole("form")).toHaveCount(0);
  await expect(page.getByLabel("ServiceName")).toHaveCount(0);
});

// Spec 0016, CB-2: + düğmesi boş, dolu ve "Durum güncellenemedi" hâlinde başlık satırında; pencere dışında form yok;
// yerleşim 0014 CB-2 sırasıyla, 320 px'te taşmaz.
test("0016 CB-2 + düğmesi başlık satırında sağda, adı ve ipucu Uygulama ekle, en az 40 px; dolu, boş ve Durum güncellenemedi hâlinde görünür; yerleşim ve 320 px", async ({ page }) => {
  await girisYap(page, EKRAN);
  await expect(page.getByText("Henüz izlenen uygulama yok")).toBeVisible();
  await artiBaslikSatirinda(page);
  await pencereDisindaFormYok(page);

  const ad = yeniServisAdi();
  await saglikAyarla(`/${ad}`, 200, 5_000);
  await uygulamaEkle(page, ad, saglikAdresi(`/${ad}`));
  for (const genislik of [1280, 320]) {
    await page.setViewportSize({ width: genislik, height: 900 });
    await artiBaslikSatirinda(page);
    await pencereDisindaFormYok(page);
    const baslik = (await page.getByRole("heading", { level: 1 }).boundingBox())!;
    const dugme = (await arti(page).boundingBox())!;
    const grafik = (await page.getByRole("region", { name: "Durum dağılımı", exact: true }).boundingBox())!;
    expect(grafik.y, `${genislik}: grafik başlık satırının altında`).toBeGreaterThanOrEqual(Math.max(baslik.y + baslik.height, dugme.y + dugme.height));
    expect(await page.locator("main").evaluate((el) => el.scrollWidth - el.clientWidth), `${genislik}: içerik taşmaz`).toBeLessThanOrEqual(0);
  }

  await page.setViewportSize({ width: 1280, height: 900 });
  await page.route("**/durum/uygulamalar", (route) => route.fulfill({ status: 503, body: "{}" }));
  await expect(page.getByText("Durum güncellenemedi; son bilinen durum gösteriliyor.")).toBeVisible({ timeout: 15_000 });
  await artiBaslikSatirinda(page);
});

// Spec 0016, CB-2 ve E-2 (review 1 F-2): başlık satırında 200 karakterlik bir adın başarı mesajı varken 320 px'te
// içerik taşmaz; başlık, mesaj ve + düğmesi görünür; "Durum dağılımı" başlık satırının altındadır.
test("0016 CB-2 200 karakterlik adın başarı mesajıyla 320 px'te başlık satırı taşmaz", async ({ page }) => {
  const ad = `${yeniServisAdi()}-${"x".repeat(200)}`.slice(0, 200);
  await saglikAyarla(`/uzun-ad`, 200, 5_000);
  await page.setViewportSize({ width: 320, height: 900 });
  await girisYap(page, EKRAN);
  await ac(page);
  await kaydetIle(page, ad, saglikAdresi("/uzun-ad"));
  await expect(pencere(page)).toHaveCount(0);
  await expect(basariMesaji(page, ad)).toBeVisible();

  expect(await page.locator("main").evaluate((el) => el.scrollWidth - el.clientWidth), "içerik yatay taşmaz").toBeLessThanOrEqual(0);
  const baslik = (await page.getByRole("heading", { level: 1, name: "İzlenen uygulamalar" }).boundingBox())!;
  const mesaj = (await basariMesaji(page, ad).boundingBox())!;
  const dugme = (await arti(page).boundingBox())!;
  const grafik = (await page.getByRole("region", { name: "Durum dağılımı", exact: true }).boundingBox())!;
  for (const [ne, kutu] of [["başlık", baslik], ["mesaj", mesaj], ["+ düğmesi", dugme]] as const) {
    expect(kutu.x, `${ne} solda taşmaz`).toBeGreaterThanOrEqual(0);
    expect(kutu.x + kutu.width, `${ne} sağda taşmaz`).toBeLessThanOrEqual(320);
  }
  expect(baslik.width, "başlık sıkışmaz (tek kelime sütununa düşmez)").toBeGreaterThanOrEqual(120);
  expect(mesaj.width, "mesaj okunabilir genişlikte").toBeGreaterThanOrEqual(200);
  expect(grafik.y, "grafik başlık satırının altında").toBeGreaterThanOrEqual(Math.max(baslik.y + baslik.height, mesaj.y + mesaj.height, dugme.y + dugme.height));

  // Geniş ekranda (md ve üstü) aynı uzun mesajla + düğmesi başlıkla aynı satırda, sağ uçta; mesaj düğmenin solunda
  // (CB-2, E-1; review 2 N-1).
  for (const genislik of [768, 1280]) {
    await page.setViewportSize({ width: genislik, height: 900 });
    await artiBaslikSatirinda(page);
    const m = (await basariMesaji(page, ad).boundingBox())!;
    const d = (await arti(page).boundingBox())!;
    expect(m.x + m.width, `${genislik}: mesaj + düğmesinin solunda`).toBeLessThanOrEqual(d.x);
    expect(m.y, `${genislik}: mesaj + düğmesinin satırında başlar`).toBeLessThan(d.y + d.height);
    expect(await page.locator("main").evaluate((el) => el.scrollWidth - el.clientWidth), `${genislik}: içerik taşmaz`).toBeLessThanOrEqual(0);
  }
});

// Spec 0016, CB-2: yükleniyor ve "yeniden dene" hata hâllerinde + düğmesi görünmez.
test("0016 CB-2 yükleniyor ve hata hâlinde + düğmesi yok", async ({ page }) => {
  await girisYap(page, EKRAN);

  const kilit = sqlInBackground("BEGIN; LOCK TABLE monitored_apps IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'monitored_apps' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");
  await page.goto(appUrl(EKRAN), { waitUntil: "commit" });
  await expect(page.getByText("İzlenen uygulamalar yükleniyor…")).toBeVisible();
  await expect(page.getByRole("button", { name: "Uygulama ekle" })).toHaveCount(0);
  await kilit;
  await expect(arti(page)).toBeVisible();

  await sql("ALTER TABLE monitored_apps RENAME TO monitored_apps_e2e_ariza");
  try {
    await page.goto(appUrl(EKRAN));
    await expect(page.getByText("İzlenen uygulamalar şu anda okunamıyor.")).toBeVisible();
    await expect(page.getByRole("button", { name: "Uygulama ekle" })).toHaveCount(0);
  } finally {
    await sql("ALTER TABLE monitored_apps_e2e_ariza RENAME TO monitored_apps");
  }
});

// Spec 0016, CB-3: pencere; arka plan kullanılamaz; Esc, Vazgeç ve × kapatır, dışarı tıklama kapatmaz; girilenler atılır;
// odak + düğmesine döner.
test("0016 CB-3 pencere: başlık, alanlar, Kaydet/Vazgeç/×; arka plan kullanılamaz; Esc, Vazgeç, × kapatır, dışarı tıklama kapatmaz; değerler atılır; odak + düğmesine döner", async ({ page }) => {
  await girisYap(page, EKRAN);
  await ac(page);

  await expect(pencere(page).getByRole("heading", { name: "Uygulama ekle" })).toBeVisible();
  await expect(adAlani(page)).toHaveValue("");
  await expect(adAlani(page)).toHaveAccessibleDescription("Log kayıtlarındaki ServiceName ile aynı yazılır.");
  await expect(adresAlani(page)).toHaveValue("");
  await expect(adresAlani(page)).toHaveAccessibleDescription("http:// ya da https:// ile başlayan tam adres.");
  await expect(kaydet(page)).toHaveText("Kaydet");
  await expect(pencere(page).getByRole("button", { name: "Vazgeç" })).toBeVisible();
  await expect(pencere(page).getByRole("button", { name: "Kapat" })).toBeVisible();
  expect(await odaktaMi(adAlani(page)), "açılınca odak ServiceName'de").toBe(true);

  // Arka plan ekran okuyucuya kapalıdır: tarayıcının erişilebilirlik ağacında sayfa başlığı ve menü yok sayılır (pencere
  // kapalıyken sayılmaz). Arka plan kullanılamaz: başlığın üstündeki nokta pencerenin arkalığına düşer.
  expect(await arkaPlanErisilebilir(page), "pencere açıkken arka plan erişilebilirlik ağacında").toEqual([]);
  const baslik = (await page.getByRole("heading", { level: 1, name: "İzlenen uygulamalar", includeHidden: true }).boundingBox())!;
  expect(
    await page.evaluate(([x, y]) => document.elementFromPoint(x, y)?.tagName, [baslik.x + 5, baslik.y + baslik.height / 2]),
    "başlığa tıklama pencereye düşer",
  ).toBe("DIALOG");
  await page.mouse.click(5, 5); // pencere dışı
  await expect(pencere(page)).toBeVisible();

  const kapatmalar: [string, (p: Page) => Promise<void>][] = [
    ["Esc", (p) => p.keyboard.press("Escape")],
    ["Vazgeç", (p) => pencere(p).getByRole("button", { name: "Vazgeç" }).click()],
    ["×", (p) => pencere(p).getByRole("button", { name: "Kapat" }).click()],
  ];
  for (const [ad, kapat] of kapatmalar) {
    if (!(await pencere(page).isVisible())) await ac(page);
    await adAlani(page).fill(`yazilan-${ad}`);
    await adresAlani(page).fill("http://yazilan.local/health");
    await kapat(page);
    await expect(pencere(page), `${ad} kapatır`).toHaveCount(0);
    await expect.poll(() => odaktaMi(arti(page)), { message: `${ad}: odak + düğmesine döner` }).toBe(true);
    await ac(page);
    await expect(adAlani(page), `${ad}: girilenler atılır`).toHaveValue("");
    await expect(adresAlani(page)).toHaveValue("");
  }
  await expect(page.getByRole("main").getByText(/yazilan-/)).toHaveCount(0);
  await page.keyboard.press("Escape");
  expect(await arkaPlanErisilebilir(page), "pencere kapalıyken arka plan erişilebilir").toEqual(["heading İzlenen uygulamalar", "navigation Ana menü"]);
});

/**
 * Chromium'un erişilebilirlik ağacında (ekran okuyucunun gördüğü) yok sayılmayan sayfa başlığı ve ana menü düğümleri.
 * Modal pencere açıkken ikisi de yok sayılır.
 */
async function arkaPlanErisilebilir(page: Page): Promise<string[]> {
  const cdp = await page.context().newCDPSession(page);
  try {
    const { nodes } = (await cdp.send("Accessibility.getFullAXTree")) as {
      nodes: { ignored: boolean; role?: { value: string }; name?: { value: string } }[];
    };
    return nodes
      .filter((n) => !n.ignored)
      .map((n) => `${n.role?.value} ${n.name?.value}`)
      .filter((s) => s === "heading İzlenen uygulamalar" || s === "navigation Ana menü")
      .sort();
  } finally {
    await cdp.detach();
  }
}

// Spec 0016, CB-3 (E-3): pencere açıkken liste güncellenir ve Down uyarısı belirir; pencere, değerler ve odak kalır.
test("0016 CB-3 pencere açıkken liste güncellenir, değerler ve odak kalır", async ({ page }) => {
  await page.clock.install();
  const down = yeniServisAdi();
  await saglikAyarla(`/${down}`, 503);
  await girisYap(page, EKRAN);
  await uygulamaEkle(page, down, saglikAdresi(`/${down}`));
  await expect(ayaktaSatiri(page, down)).toBeVisible();

  await ac(page);
  await adAlani(page).fill("yazilan-ad");
  await adresAlani(page).fill("http://yazilan.local/health");
  await adresAlani(page).focus();

  await expect.poll(() => sql(`SELECT status FROM monitored_apps WHERE service_name = '${down}'`), { timeout: 20_000 }).toBe("Down");
  await page.clock.fastForward(10_000);
  await expect(downKarti(page, down)).toBeAttached();
  await expect(page.locator("body").getByRole("alert").filter({ hasText: down })).toBeAttached();

  await expect(pencere(page)).toBeVisible();
  await expect(adAlani(page)).toHaveValue("yazilan-ad");
  await expect(adresAlani(page)).toHaveValue("http://yazilan.local/health");
  expect(await odaktaMi(adresAlani(page)), "odak kaybolmaz").toBe(true);
});

// Spec 0016, CB-3 (review 1 F-1): kayıt sürerken Vazgeç ve × devre dışı, Esc kapatmaz; pencere yine de kapanırsa
// (tarayıcı sınırı) başarılı kaydın mesajı başlık satırında görünür.
test("0016 CB-3 kayıt sürerken pencere kapatılamaz; yine de kapanırsa başarı mesajı görünür", async ({ page }) => {
  const ilk = yeniServisAdi();
  const ikinci = yeniServisAdi();
  await saglikAyarla(`/${ilk}`, 200, 5_000);
  await saglikAyarla(`/${ikinci}`, 200, 5_000);
  await girisYap(page, EKRAN);
  const gonderim = (url: URL) => url.pathname === EKRAN;
  await page.route(gonderim, async (route) => {
    if (route.request().method() === "POST") await new Promise((r) => setTimeout(r, 2_000));
    await route.continue();
  });

  await ac(page);
  await kaydetIle(page, ilk, saglikAdresi(`/${ilk}`));
  await expect(kaydet(page)).toHaveText("Kaydediliyor…");
  await expect(pencere(page).getByRole("button", { name: "Vazgeç" })).toBeDisabled();
  await expect(pencere(page).getByRole("button", { name: "Kapat" })).toBeDisabled();
  await page.keyboard.press("Escape");
  await expect(pencere(page), "Esc kayıt sürerken kapatmaz").toBeVisible();
  await expect(pencere(page)).toHaveCount(0);
  await expect(basariMesaji(page, ilk)).toBeVisible();

  // Tarayıcı yine de kapatırsa (ör. kullanıcı etkileşimi olmadan gelen ikinci Esc): kayıt tamamlanınca mesaj görünür.
  await ac(page);
  await kaydetIle(page, ikinci, saglikAdresi(`/${ikinci}`));
  await expect(kaydet(page)).toHaveText("Kaydediliyor…");
  await page.locator("dialog").evaluate((d: HTMLDialogElement) => d.close());
  await expect(pencere(page)).toHaveCount(0);
  await expect(basariMesaji(page, ikinci)).toBeVisible();
  await expect(ayaktaSatiri(page, ikinci)).toHaveCount(1);

  // Zorla kapanan pencere kayıt sürerken yeniden açılıp yazılırsa, eski kaydın sonucu yeni pencereyi kapatmaz, girilenleri
  // silmez ve mesajı açık pencerenin arkasında göstermez (review 2 N-2).
  const ucuncu = yeniServisAdi();
  await saglikAyarla(`/${ucuncu}`, 200, 5_000);
  await ac(page);
  await kaydetIle(page, ucuncu, saglikAdresi(`/${ucuncu}`));
  await expect(kaydet(page)).toHaveText("Kaydediliyor…");
  await page.locator("dialog").evaluate((d: HTMLDialogElement) => d.close());
  await ac(page);
  await adAlani(page).fill("yeni-pencerede-yazilan");
  await expect(ayaktaSatiri(page, ucuncu)).toHaveCount(1, { timeout: 10_000 }); // eski kayıt tamamlandı
  await expect(pencere(page), "yeni pencere açık kalır").toBeVisible();
  await expect(adAlani(page), "girilen değer kalır").toHaveValue("yeni-pencerede-yazilan");
  await expect(basariMesaji(page, ucuncu), "mesaj açık pencerenin arkasında gösterilmez").toHaveCount(0);
  await page.unroute(gonderim);
});

// Spec 0016, CB-4: Kaydediliyor… ve ikinci seçim yok; pencere kapanır, uygulama listede Bilinmiyor durumuyla, başlık
// satırında mesaj; mesaj pencere yeniden açılınca kalkar (E-1).
test("0016 CB-4 kayıt: Kaydediliyor…, pencere kapanır, listede Bilinmiyor, başlık satırında mesaj", async ({ page }) => {
  const ilk = yeniServisAdi();
  const ikinci = yeniServisAdi();
  await saglikAyarla(`/${ilk}`, 200, 5_000);
  await saglikAyarla(`/${ikinci}`, 200, 5_000);
  await girisYap(page, EKRAN);

  // Gönderim (server action) ekranın adresine POST'tur; yavaşlatılır ki kaydediliyor hâli görülsün.
  let gonderim = 0;
  const yavaslat = async (route: import("@playwright/test").Route) => {
    if (route.request().method() === "POST") {
      gonderim++;
      await new Promise((r) => setTimeout(r, 1_500));
    }
    await route.continue();
  };
  // unroute aynı eşleştirici başvurusuyla kaldırır (review 1 F-3).
  const gonderimAdresi = (url: URL) => url.pathname === EKRAN;
  await page.route(gonderimAdresi, yavaslat);
  await ac(page);
  await kaydetIle(page, ilk, saglikAdresi(`/${ilk}`));
  await expect(kaydet(page)).toHaveText("Kaydediliyor…");
  await expect(kaydet(page)).toBeDisabled();
  await kaydet(page).click({ force: true });

  await expect(pencere(page)).toHaveCount(0);
  expect(gonderim, "ikinci seçim gönderim yapmaz").toBe(1);
  await page.unroute(gonderimAdresi, yavaslat);
  await expect(basariMesaji(page, ilk)).toBeVisible();
  const mesaj = (await basariMesaji(page, ilk).boundingBox())!;
  const dugme = (await arti(page).boundingBox())!;
  expect(mesaj.x + mesaj.width, "mesaj + düğmesinin solunda").toBeLessThanOrEqual(dugme.x);
  await expect(ayaktaSatiri(page, ilk)).toHaveCount(1);
  await expect(ayaktaSatiri(page, ilk).getByRole("cell").first()).toHaveText("Bilinmiyor");
  await ekleyenYok(page);
  await expect(page).toHaveURL((url) => url.pathname === EKRAN);

  // Pencere yeniden açılınca önceki mesaj kalkar; ikinci kayıt da listeye girer.
  await ac(page);
  await expect(basariMesaji(page, ilk)).toHaveCount(0);
  await kaydetIle(page, ikinci, saglikAdresi(`/${ikinci}`));
  await expect(pencere(page)).toHaveCount(0);
  await expect(basariMesaji(page, ikinci)).toBeVisible();
  await expect(ayaktaSatiri(page, ikinci)).toHaveCount(1);
  expect(gonderim, "yavaşlatma kaldırıldı: ikinci kayıt sayılmaz").toBe(1);
});

// Spec 0016, CB-4 (E-1): başarı mesajı süreyle kaybolmaz; ekranın 10 sn'lik güncellemeleri de onu silmez (VERIFY G-1).
test("0016 CB-4 başarı mesajı süreyle kaybolmaz", async ({ page }) => {
  await page.clock.install();
  const ad = yeniServisAdi();
  await saglikAyarla(`/${ad}`, 200, 5_000);
  await girisYap(page, EKRAN);
  await ac(page);
  await kaydetIle(page, ad, saglikAdresi(`/${ad}`));
  await expect(basariMesaji(page, ad)).toBeVisible();

  await page.clock.fastForward(60_000);
  await page.clock.fastForward(60_000);
  await expect(ayaktaSatiri(page, ad)).toBeVisible();
  await expect(basariMesaji(page, ad), "2 dk sonra mesaj hâlâ görünür").toBeVisible();
});

// Spec 0016, CB-4: geçersiz ServiceName, kural dışı adresler ve zaten izlenen ServiceName alan yanında; pencere açık
// kalır, değerler korunur, uygulama eklenmez.
test("0016 CB-4 reddedilen kayıt: alan hataları, aynı ServiceName, değerler korunur", async ({ page }) => {
  const ad = yeniServisAdi();
  await saglikAyarla(`/${ad}`, 200, 5_000);
  await girisYap(page, EKRAN);
  await ac(page);
  await kaydetIle(page, ad, saglikAdresi(`/${ad}`));
  await expect(basariMesaji(page, ad)).toBeVisible();
  await ac(page);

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
    await kaydetIle(page, deneme, adres);
    const alanOgesi = pencere(page).getByLabel(alan);
    await expect(alanOgesi).toHaveAttribute("aria-invalid", "true");
    await expect(alanOgesi).toHaveAccessibleDescription(new RegExp(mesaj));
    await expect.poll(() => odaktaMi(alanOgesi), { message: "odak ilk hatalı alanda" }).toBe(true);
    await expect(pencere(page)).toBeVisible();
    await expect(adAlani(page)).toHaveValue(deneme);
    await expect(adresAlani(page)).toHaveValue(adres);
  }

  await page.keyboard.press("Escape");
  await expect(uygulamaOgesi(page, ad)).toHaveCount(1);
  for (const deneme of reddedilenler.slice(1)) {
    await expect(uygulamaOgesi(page, deneme)).toHaveCount(0);
  }
});

// Spec 0016, CB-4 (0005 AC-11): 200 uygulama varken nedeni pencerede yazar; değerler korunur, odak ServiceName'de.
test("0016 CB-4 200 sınırında eklenemeyişin nedeni pencerede yazar, değerler korunur", async ({ page }) => {
  await sql(
    `INSERT INTO monitored_apps (id, service_name, health_url, status, consecutive_failures, next_check_at, created_at, created_by)
     SELECT gen_random_uuid(), 'e2e-sinir-' || i, '${saglikAdresi("/sinir")}', 'Unknown', 0, now() + interval '1 hour', now(), gen_random_uuid()
     FROM generate_series(1, 200) AS i`,
  );
  try {
    const ad = yeniServisAdi();
    const adres = saglikAdresi(`/${ad}`);
    await girisYap(page, EKRAN);
    await ac(page);
    await kaydetIle(page, ad, adres);

    await expect(pencere(page).getByRole("alert").filter({ hasText: "En fazla 200 uygulama izlenebilir." })).toBeVisible();
    await expect.poll(() => odaktaMi(adAlani(page)), { message: "200 sınırında odak ServiceName'de" }).toBe(true);
    await expect(pencere(page)).toBeVisible();
    await expect(adAlani(page)).toHaveValue(ad);
    await expect(adresAlani(page)).toHaveValue(adres);
    await expect(page.getByText(/izlemeye alındı/)).toHaveCount(0);
    expect(await sql(`SELECT count(*) FROM monitored_apps WHERE service_name = '${ad}'`)).toBe("0");
  } finally {
    await izlemeleriTemizle();
  }
});

// Spec 0016, CB-4: sistem yanıt vermezken genel mesaj; değerler korunur, odak ServiceName'de; aynı mesaj ikinci
// denemede yeniden duyurulur (0015 review F-3).
test("0016 CB-4 sistem yanıt vermezken genel hata, değerler korunur", async ({ page }) => {
  const ad = yeniServisAdi();
  const adres = saglikAdresi(`/${ad}`);
  await girisYap(page, EKRAN);
  await ac(page);

  await sql("ALTER TABLE monitored_apps RENAME TO monitored_apps_e2e_ariza");
  try {
    await kaydetIle(page, ad, adres);
    const hata = pencere(page).getByRole("alert").filter({ hasText: GENEL_HATA });
    await expect(hata).toBeVisible();
    await expect.poll(() => odaktaMi(adAlani(page)), { message: "genel hatada odak ServiceName'de" }).toBe(true);
    await expect(adAlani(page)).toHaveValue(ad);
    await expect(adresAlani(page)).toHaveValue(adres);
    await expect(page.getByText(/izlemeye alındı/)).toHaveCount(0);

    await hata.evaluate((el) => el.setAttribute("data-ilk-deneme", ""));
    await kaydet(page).click();
    await expect(pencere(page).locator("[role=alert][data-ilk-deneme]")).toHaveCount(0);
    await expect(hata).toBeVisible();
  } finally {
    await sql("ALTER TABLE monitored_apps_e2e_ariza RENAME TO monitored_apps");
  }
});

// G-2 (0016 VERIFY bulgusu; hata düzeltme reprodüksiyonu): pencere açıkken oturumun süresi dolarsa "Kaydet" kullanıcıyı
// süre bilgisiyle giriş ekranına götürür (0004 AC-10, R-8, R-9); hata ekranı çıkmaz, uygulama eklenmez.
test("G-2 süresi dolmuş oturumda pencereden kayıt giriş ekranına süre bilgisiyle götürür, uygulama eklenmez", async ({ page, context }) => {
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);
  await ac(page);
  // Arka plan yoklaması (`/durum/…`) süresi dolmuş çerezi action'dan önce görürse middleware çerezi siler ve giriş
  // ekranı süre bilgisini gösteremez; test yalnızca action'ın yolunu sınar.
  await page.route(/\/durum\//, (route) => route.abort());
  await context.addCookies([{ name: "aihub_session", value: await suresiDolmusOturum(), url: appUrl("/") }]);

  await kaydetIle(page, ad, saglikAdresi(`/${ad}`));

  await expect(page).toHaveURL((url) => url.pathname === "/giris" && url.searchParams.get("returnTo") === EKRAN);
  await expect(page.getByRole("status")).toContainText("Oturumunuzun süresi doldu");
  await expect(page.getByText("İzlenen uygulamalar şu anda okunamıyor.")).toHaveCount(0);
  expect(await sql(`SELECT count(*) FROM monitored_apps WHERE service_name = '${ad}'`)).toBe("0");
});

// G-2 (review 1, bulgu 2): gerçekte en olası yol: yoklama çerezi action'dan önce silmiştir. "Kaydet" yine giriş
// ekranına götürür; hata ekranı çıkmaz, uygulama eklenmez. (Süre bilgisinin bu yolda kaybolması ayrı iştir: G-2b.)
test("G-2 çerezi silinmiş oturumda pencereden kayıt giriş ekranına götürür, uygulama eklenmez", async ({ page, context }) => {
  const ad = yeniServisAdi();
  await girisYap(page, EKRAN);
  await ac(page);
  await context.clearCookies();

  await kaydetIle(page, ad, saglikAdresi(`/${ad}`));

  await expect(page).toHaveURL((url) => url.pathname === "/giris" && url.searchParams.get("returnTo") === EKRAN);
  await expect(page.getByLabel("Kullanıcı adı")).toBeVisible();
  await expect(page.getByText("İzlenen uygulamalar şu anda okunamıyor.")).toHaveCount(0);
  expect(await sql(`SELECT count(*) FROM monitored_apps WHERE service_name = '${ad}'`)).toBe("0");
});

// Spec 0016, CB-5: + düğmesi ana içerikte ilk odak durağı; ekleme yalnızca klavyeyle; odak pencerede kalır; hata ve
// başarı duyurulur; başarıda odak + düğmesine; axe pencere açık ve kapalı, açık ve koyu temada temiz; 320 px.
test("0016 CB-5 yalnızca klavye; odak; duyurular; axe açık/kapalı pencere, açık/koyu tema; 320 px", async ({ page }) => {
  const ad = yeniServisAdi();
  await saglikAyarla(`/${ad}`, 200, 5_000);
  await girisYap(page, EKRAN);

  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `pencere kapalı, ${tema}`).toEqual([]);
  }

  // Tab sırası belgenin başından ("İçeriğe geç") başlar; `body.focus()` sıralı gezinmeyi sıfırlamaz (main'deki R-03, #33).
  await page.getByRole("link", { name: "İçeriğe geç" }).focus();
  let ilkDurak = "";
  for (let i = 0; i < 30 && !ilkDurak; i++) {
    await page.keyboard.press("Tab");
    ilkDurak = await page.evaluate(() => {
      const el = document.activeElement;
      return el && el.closest("main") ? `${el.tagName} ${el.getAttribute("aria-label") ?? el.textContent?.trim()}` : "";
    });
  }
  expect(ilkDurak, "ana içerikte ilk odak durağı").toBe("BUTTON Uygulama ekle");
  await page.keyboard.press("Enter");
  await expect(pencere(page)).toBeVisible();
  expect(await odaktaMi(adAlani(page))).toBe(true);

  // Tab pencerenin dışına çıkmaz.
  for (let i = 0; i < 8; i++) {
    await page.keyboard.press("Tab");
    expect(await pencere(page).evaluate((d) => d.contains(document.activeElement)), `Tab ${i + 1}: odak pencerede`).toBe(true);
  }
  // Shift+Tab da pencereden çıkmaz: ServiceName → × (ilk öğe) → Kaydet (son öğe) (review 1 F-5).
  await adAlani(page).focus();
  await page.keyboard.press("Shift+Tab");
  expect(await odaktaMi(pencere(page).getByRole("button", { name: "Kapat" })), "Shift+Tab: ×").toBe(true);
  await page.keyboard.press("Shift+Tab");
  expect(await odaktaMi(kaydet(page)), "Shift+Tab ilk öğeden son öğeye döner").toBe(true);

  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `pencere açık, ${tema}`).toEqual([]);
  }

  await adAlani(page).focus();
  await page.keyboard.type(ad);
  await page.keyboard.press("Tab");
  expect(await odaktaMi(adresAlani(page))).toBe(true);
  await page.keyboard.type("ftp://odeme.kurum.local/health");
  await page.keyboard.press("Enter");
  await expect(adresAlani(page)).toHaveAttribute("aria-invalid", "true");
  await expect.poll(() => odaktaMi(adresAlani(page)), { message: "hatadan sonra odak ilk hatalı alanda" }).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `alan hatası, ${tema}`).toEqual([]);
  }

  await page.keyboard.press("Control+A");
  await page.keyboard.type(saglikAdresi(`/${ad}`));
  await page.keyboard.press("Enter");
  await expect(pencere(page)).toHaveCount(0);
  await expect(page.getByRole("main").locator("[aria-live=polite]").filter({ hasText: `${ad} izlemeye alındı.` })).toHaveCount(1);
  await expect.poll(() => odaktaMi(arti(page)), { message: "başarıdan sonra odak + düğmesinde" }).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `başarı mesajı, ${tema}`).toEqual([]);
  }

  await page.setViewportSize({ width: 320, height: 700 });
  await ac(page);
  const kutu = (await pencere(page).boundingBox())!;
  expect(kutu.x, "pencere solda taşmaz").toBeGreaterThanOrEqual(0);
  expect(kutu.x + kutu.width, "pencere sağda taşmaz").toBeLessThanOrEqual(320);
  for (const oge of [adAlani(page), adresAlani(page), kaydet(page)]) {
    const b = (await oge.boundingBox())!;
    expect(b.x + b.width).toBeLessThanOrEqual(320);
  }
});
