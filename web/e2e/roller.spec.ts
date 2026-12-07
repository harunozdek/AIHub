import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Locator, type Page } from "@playwright/test";
import { appUrl, cikisYap, girisFormunuDoldur, girisYap, kullaniciEkleUi, sql, sqlInBackground, yeniKullaniciAdi } from "./seed";

// Spec 0023 — AC-10, AC-11, AC-13: Roller ekranı.

const EKRAN = "/roller";
const SIFRE = "roller-sifresi-123";
const GENEL_HATA = "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.";
const SABIT = "id IN ('00000000-0000-7000-8000-000000000001', '00000000-0000-7000-8000-000000000003')";
const wcag21aa = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

/** Çok deyimli SQL `sqlInBackground` ile koşar (bitmesi beklenir; `sql` tek sonuç okur). Testlerin eklediği rolleri siler (adları "e2e-rol-" ile başlar; kullanıcıları önce Yetkisiz'e alınır). */
async function rolleriTemizle() {
  await sqlInBackground(
    "UPDATE users SET role_id = '00000000-0000-7000-8000-000000000003' WHERE role_id IN (SELECT id FROM roles WHERE name LIKE 'e2e-rol-%'); " +
      "DELETE FROM roles WHERE name LIKE 'e2e-rol-%';",
  );
}

test.beforeEach(rolleriTemizle);
test.afterEach(rolleriTemizle);

function yeniRolAdi() {
  return `e2e-rol-${Date.now().toString(36)}${Math.floor(Math.random() * 1e4)}`;
}

function arti(page: Page) {
  return page.getByRole("main").getByRole("button", { name: "Rol ekle", exact: true });
}

function pencere(page: Page) {
  return page.getByRole("dialog");
}

function adAlani(page: Page) {
  return pencere(page).getByLabel("Rol adı");
}

function satir(page: Page, ad: string) {
  return page.getByRole("main").getByRole("row").filter({ has: page.getByRole("cell", { name: new RegExp(`^${ad}( Sabit rol)?$`) }) });
}

async function odaktaMi(alan: Locator): Promise<boolean> {
  return alan.evaluate((el) => el === document.activeElement);
}

async function kapanistanSonraOdakta(page: Page, alan: Locator): Promise<boolean> {
  await page.evaluate(() => new Promise((r) => setTimeout(r, 100)));
  return odaktaMi(alan);
}

async function axeIhlalleri(page: Page) {
  const sonuc = await new AxeBuilder({ page }).withTags(wcag21aa).analyze();
  return sonuc.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`);
}

/** + ile rol ekler; pencere kapanır, rol listede görünür. */
async function rolEkle(page: Page, ad: string, yetkiler: string[] = []) {
  await arti(page).click();
  await adAlani(page).fill(ad);
  for (const y of yetkiler) await pencere(page).getByRole("checkbox", { name: y }).check();
  await pencere(page).getByRole("button", { name: "Kaydet" }).click();
  await expect(pencere(page)).toHaveCount(0);
  await expect(satir(page, ad)).toBeVisible();
}

/** Süper Admin olmayan ("Tam yetki") bir kullanıcıyla giriş yapar. */
async function tamYetkiliGiris(page: Page) {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, ad, SIFRE, "Tam Yetkili", "Tam yetki");
  await cikisYap(page);
  await page.goto(appUrl("/giris"));
  await girisFormunuDoldur(page, ad, SIFRE);
  await expect(page).toHaveURL(appUrl("/dashboard"));
}

test("AC-10 menüde Log kaynakları'ndan sonra Roller; sıralama, Sabit rol etiketi, yetki adları ve kullanıcı sayısı; sabit rolde düğme yok", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  // Bağlantı layout'u bekletmemek için Suspense içinde sonradan gelir; sıra, gelince okunur.
  await expect(page.getByRole("navigation").getByRole("link", { name: "Roller" })).toBeVisible();
  const baglantilar = await page.getByRole("navigation").getByRole("link").allTextContents();
  expect(baglantilar.indexOf("Roller"), "Roller, Log kaynakları'ndan hemen sonra").toBe(baglantilar.indexOf("Log kaynakları") + 1);

  await rolEkle(page, ad, ["Log kaynakları: Yönet", "Loglar: Görüntüle"]);
  const adlar = (await page.getByRole("main").locator("tbody tr td:first-child").allInnerTexts()).map((t) => t.replace("Sabit rol", "").trim());
  expect(adlar.slice(0, 2), "önce Süper Admin, sonra Yetkisiz").toEqual(["Süper Admin", "Yetkisiz"]);

  const sa = satir(page, "Süper Admin");
  await expect(sa).toContainText("Sabit rol");
  await expect(sa.getByRole("cell").nth(1)).toHaveText("Bütün yetkiler");
  await expect(sa.getByRole("cell").nth(2)).toHaveText(/^[1-9]\d*$/);
  await expect(sa.getByRole("button")).toHaveCount(0);
  const yetkisiz = satir(page, "Yetkisiz");
  await expect(yetkisiz).toContainText("Sabit rol");
  await expect(yetkisiz.getByRole("cell").nth(1)).toHaveText("Yetki yok");
  await expect(yetkisiz.getByRole("button")).toHaveCount(0);

  const yeni = satir(page, ad);
  await expect(yeni).not.toContainText("Sabit rol");
  await expect(yeni.getByRole("cell").nth(1)).toHaveText("Loglar: görüntüle, Log kaynakları: görüntüle, Log kaynakları: yönet");
  await expect(yeni.getByRole("cell").nth(2)).toHaveText("0");
  await expect(yeni.getByRole("button", { name: `${ad}: Düzenle` })).toBeVisible();
  await expect(yeni.getByRole("button", { name: `${ad}: Sil` })).toBeVisible();
  await expect(page.getByText("Henüz özel rol yok")).toHaveCount(0);
});

test("AC-10 yalnızca sabit roller varken liste görünür ve altında Henüz özel rol yok yazar", async ({ page }) => {
  await girisYap(page, EKRAN);
  // Özel roller ve kullanıcılarının rolleri test boyunca yedeklenir, sonra geri yüklenir.
  await sqlInBackground(
    `CREATE TABLE e2e_rol_yedek AS SELECT * FROM roles WHERE NOT (${SABIT}); ` +
      `CREATE TABLE e2e_kullanici_rol_yedek AS SELECT id, role_id FROM users WHERE role_id IN (SELECT id FROM e2e_rol_yedek); ` +
      `UPDATE users SET role_id = '00000000-0000-7000-8000-000000000003' WHERE id IN (SELECT id FROM e2e_kullanici_rol_yedek); ` +
      `DELETE FROM roles WHERE NOT (${SABIT});`,
  );
  try {
    await page.reload();
    await expect(satir(page, "Süper Admin")).toBeVisible();
    await expect(satir(page, "Yetkisiz")).toBeVisible();
    await expect(page.getByRole("main").getByRole("row")).toHaveCount(3);
    await expect(page.getByText("Henüz özel rol yok")).toBeVisible();
  } finally {
    await sqlInBackground(
      "INSERT INTO roles SELECT * FROM e2e_rol_yedek; " +
        "UPDATE users u SET role_id = y.role_id FROM e2e_kullanici_rol_yedek y WHERE u.id = y.id; " +
        "DROP TABLE e2e_rol_yedek; DROP TABLE e2e_kullanici_rol_yedek;",
    );
  }
});

test("AC-10 liste okunamazsa yeniden dene görünür; düzelince liste gelir", async ({ page }) => {
  await girisYap(page, EKRAN);
  await expect(satir(page, "Süper Admin")).toBeVisible();
  // Kullanıcının oturumu rol tablosunu okuduğu için arıza oturum doğrulamasını da düşürür; panel "yeniden dene" gösterir.
  await sql("ALTER TABLE roles RENAME TO roles_e2e_ariza");
  try {
    await page.reload();
    await expect(page.getByRole("alert").filter({ hasText: "Roller şu anda okunamıyor." })).toBeVisible();
  } finally {
    await sql("ALTER TABLE roles_e2e_ariza RENAME TO roles");
  }
  await page.getByRole("button", { name: "Yeniden dene" }).click();
  await expect(satir(page, "Süper Admin")).toBeVisible();
});

test("AC-10 Süper Admin olmayan kullanıcı menüde Roller'i görmez; adresi açınca yetkiniz yok görür, liste gösterilmez", async ({ page }) => {
  await tamYetkiliGiris(page);
  // goto belge yüklenene kadar bekler: Suspense içindeki bağlantının akışı bitmiştir, yokluğu anlamlıdır.
  await page.goto(appUrl(EKRAN));
  await expect(page.getByRole("navigation").getByRole("link", { name: "Roller" })).toHaveCount(0);
  await expect(page.getByText("Bu sayfayı görme yetkiniz yok.")).toBeVisible();
  await expect(page.getByRole("table")).toHaveCount(0);
  await expect(arti(page)).toHaveCount(0);
});

test("AC-11 ekleme: Yönet işaretlenince Görüntüle işaretli ve devre dışı; Yönet kaldırılınca Görüntüle seçilebilir", async ({ page }) => {
  await girisYap(page, EKRAN);
  await arti(page).click();
  const gor = pencere(page).getByRole("checkbox", { name: "Kullanıcılar: Görüntüle" });
  const yon = pencere(page).getByRole("checkbox", { name: "Kullanıcılar: Yönet" });
  await expect(gor).not.toBeChecked();
  await yon.check();
  await expect(gor).toBeChecked();
  await expect(gor).toBeDisabled();
  await yon.uncheck();
  await expect(gor).toBeEnabled();
  await expect(gor).toBeChecked();
  // Yalnızca okunan ekranlarda Yönet yoktur.
  await expect(pencere(page).getByRole("checkbox", { name: "Dashboard: Yönet" })).toHaveCount(0);
  await expect(pencere(page).getByRole("checkbox", { name: "Loglar: Yönet" })).toHaveCount(0);
  await expect(pencere(page).getByRole("group", { name: "Kullanıcılar" })).toBeVisible();
});

test("AC-11 alan hataları: boş, 50 karakterden uzun ve kullanılan ad; değerler pencerede kalır", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  await rolEkle(page, ad);
  await arti(page).click();
  await pencere(page).getByRole("checkbox", { name: "Loglar: Görüntüle" }).check();

  for (const [deger, mesaj] of [
    ["   ", "boş olamaz"],
    ["e2e-rol-" + "x".repeat(43), "en fazla 50 karakter"],
    [ad.toUpperCase(), "zaten kullanılıyor"],
    ["  Tam YETKİ ", "zaten kullanılıyor"],
  ] as const) {
    await adAlani(page).fill(deger);
    await pencere(page).getByRole("button", { name: "Kaydet" }).click();
    await expect(adAlani(page)).toHaveAttribute("aria-invalid", "true");
    await expect(adAlani(page)).toHaveAccessibleDescription(new RegExp(mesaj));
    await expect(adAlani(page)).toHaveValue(deger);
    await expect(pencere(page).getByRole("checkbox", { name: "Loglar: Görüntüle" })).toBeChecked();
  }
  expect(await sql("SELECT count(*) FROM roles WHERE name LIKE 'e2e-rol-x%'")).toBe("0");
});

test("AC-11 düzenleme mevcut değerlerle açılır ve kaydedilir; kaydedilirken Kaydediliyor ve ikinci kez seçilemez", async ({ page }) => {
  const ad = yeniRolAdi();
  const yeniAd = yeniRolAdi();
  await girisYap(page, EKRAN);
  await rolEkle(page, ad, ["İzlenen uygulamalar: Yönet"]);

  const duzenle = satir(page, ad).getByRole("button", { name: `${ad}: Düzenle` });
  await duzenle.click();
  await expect(pencere(page).getByRole("heading", { name: "Rolü düzenle" })).toBeVisible();
  await expect(adAlani(page)).toHaveValue(ad);
  await expect(pencere(page).getByRole("checkbox", { name: "İzlenen uygulamalar: Yönet" })).toBeChecked();
  await expect(pencere(page).getByRole("checkbox", { name: "İzlenen uygulamalar: Görüntüle" })).toBeDisabled();
  await adAlani(page).fill(yeniAd);
  await pencere(page).getByRole("checkbox", { name: "İzlenen uygulamalar: Yönet" }).uncheck();
  await pencere(page).getByRole("checkbox", { name: "Dashboard: Görüntüle" }).check();

  const kilit = sqlInBackground("BEGIN; LOCK TABLE roles IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'roles' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");
  await pencere(page).getByRole("button", { name: "Kaydet" }).click();
  await expect(pencere(page).getByRole("button", { name: "Kaydediliyor…" })).toBeDisabled();
  await expect(pencere(page).getByRole("button", { name: "Vazgeç" })).toBeDisabled();
  await kilit;

  await expect(pencere(page)).toHaveCount(0);
  await expect(satir(page, yeniAd).getByRole("cell").nth(1)).toHaveText("Dashboard: görüntüle, İzlenen uygulamalar: görüntüle");
  await expect(satir(page, ad)).toHaveCount(0);
});

test("AC-11 silme: Vazgeç değiştirmez; kullanıcısı olan rol sayıyla reddedilir, pencere açık kalır; boş rol silinir", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  await rolEkle(page, ad);

  const sil = satir(page, ad).getByRole("button", { name: `${ad}: Sil` });
  await sil.click();
  await expect(pencere(page)).toContainText(`${ad} rolü silinsin mi?`);
  await pencere(page).getByRole("button", { name: "Vazgeç" }).click();
  await expect(pencere(page)).toHaveCount(0);
  await expect(satir(page, ad)).toBeVisible();

  const kullanici = yeniKullaniciAdi();
  await kullaniciEkleUi(page, kullanici, SIFRE, "Rol Sahibi", ad);
  await page.goto(appUrl(EKRAN));
  await expect(satir(page, ad).getByRole("cell").nth(2)).toHaveText("1");
  await sil.click();
  await pencere(page).getByRole("button", { name: "Sil", exact: true }).click();
  await expect(pencere(page).getByRole("alert")).toHaveText("Bu rolde 1 kullanıcı var. Önce kullanıcıları başka bir role alın.");
  await expect(pencere(page)).toBeVisible();
  await pencere(page).getByRole("button", { name: "Vazgeç" }).click();

  await sql(`UPDATE users SET role_id = '00000000-0000-7000-8000-000000000003' WHERE user_name = '${kullanici}'`);
  await page.reload();
  await sil.click();
  await pencere(page).getByRole("button", { name: "Sil", exact: true }).click();
  await expect(pencere(page)).toHaveCount(0);
  await expect(satir(page, ad)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, arti(page)), "silinen satırdan sonra odak + düğmesinde").toBe(true);
});

test("AC-11 düzenlenen rol bu arada silinmişse Rol bulunamadı; pencere kapanınca liste yenilenir", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  await rolEkle(page, ad);
  await satir(page, ad).getByRole("button", { name: `${ad}: Düzenle` }).click();
  await sql(`DELETE FROM roles WHERE name = '${ad}'`);
  await pencere(page).getByRole("button", { name: "Kaydet" }).click();
  await expect(pencere(page).getByRole("alert")).toHaveText("Rol bulunamadı.");
  await pencere(page).getByRole("button", { name: "Vazgeç" }).click();
  await expect(satir(page, ad)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, arti(page)), "satır yoksa odak + düğmesinde").toBe(true);
});

test("AC-11 sistem yanıt vermezse kayıtta ve silmede genel hata; pencere açık kalır, rol değişmez", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  await rolEkle(page, ad);

  await satir(page, ad).getByRole("button", { name: `${ad}: Düzenle` }).click();
  await adAlani(page).fill(`${ad}-degisti`);
  await sql("ALTER TABLE roles RENAME TO roles_e2e_ariza");
  try {
    await pencere(page).getByRole("button", { name: "Kaydet" }).click();
    await expect(pencere(page).getByRole("alert")).toHaveText(GENEL_HATA);
    await expect(adAlani(page)).toHaveValue(`${ad}-degisti`);
  } finally {
    await sql("ALTER TABLE roles_e2e_ariza RENAME TO roles");
  }
  await pencere(page).getByRole("button", { name: "Vazgeç" }).click();

  await satir(page, ad).getByRole("button", { name: `${ad}: Sil` }).click();
  await sql("ALTER TABLE roles RENAME TO roles_e2e_ariza");
  try {
    await pencere(page).getByRole("button", { name: "Sil", exact: true }).click();
    await expect(pencere(page).getByRole("alert")).toHaveText(GENEL_HATA);
    await expect(pencere(page)).toBeVisible();
  } finally {
    await sql("ALTER TABLE roles_e2e_ariza RENAME TO roles");
  }
  expect(await sql(`SELECT count(*) FROM roles WHERE name = '${ad}'`)).toBe("1");
});

test("AC-13 yalnızca klavye: odak pencerede kalır, Esc kapatır ve odak açan düğmeye döner; axe açık/koyu; 320 px", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `liste, ${tema}`).toEqual([]);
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
  expect(ilkDurak).toBe("BUTTON Rol ekle");
  await page.keyboard.press("Enter");
  await expect(pencere(page)).toBeVisible();
  expect(await odaktaMi(adAlani(page)), "açılınca odak Rol adı alanında").toBe(true);
  for (let i = 0; i < 16; i++) {
    await page.keyboard.press("Tab");
    expect(await pencere(page).evaluate((d) => d.contains(document.activeElement)), `Tab ${i + 1}: odak pencerede`).toBe(true);
  }

  // Yönet klavyeyle işaretlenir; Görüntüle devre dışı duyurulur.
  const yon = pencere(page).getByRole("checkbox", { name: "Log kaynakları: Yönet" });
  await yon.focus();
  await page.keyboard.press("Space");
  await expect(yon).toBeChecked();
  await expect(pencere(page).getByRole("checkbox", { name: "Log kaynakları: Görüntüle" })).toBeDisabled();

  // Alan hatası alana bağlı ve odak alanda.
  await adAlani(page).focus();
  await page.keyboard.type("Tam yetki");
  await page.keyboard.press("Enter");
  await expect(adAlani(page)).toHaveAttribute("aria-invalid", "true");
  await expect(adAlani(page)).toHaveAttribute("aria-describedby", /rol-name-hata/);
  await expect.poll(() => odaktaMi(adAlani(page))).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `alan hatası, ${tema}`).toEqual([]);
  }

  // 320 px: pencere taşmaz.
  await page.setViewportSize({ width: 320, height: 700 });
  const kutu = (await pencere(page).boundingBox())!;
  expect(kutu.x).toBeGreaterThanOrEqual(0);
  expect(kutu.x + kutu.width, "pencere sağda taşmaz").toBeLessThanOrEqual(320);
  await page.setViewportSize({ width: 1280, height: 720 });

  await page.keyboard.press("Control+A");
  await page.keyboard.type(ad);
  await page.keyboard.press("Enter");
  await expect(pencere(page)).toHaveCount(0);
  await expect(satir(page, ad)).toBeVisible();
  expect(await kapanistanSonraOdakta(page, arti(page)), "kayıttan sonra odak + düğmesinde").toBe(true);

  // Düzenle: Esc kapatır, odak açan düğmeye döner.
  const duzenle = satir(page, ad).getByRole("button", { name: `${ad}: Düzenle` });
  await duzenle.focus();
  await page.keyboard.press("Enter");
  await expect(pencere(page)).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(pencere(page)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, duzenle), "Esc'den sonra odak Düzenle'de").toBe(true);

  // Sil onayı: odak Vazgeç'te; axe; Esc kapatır, odak açan düğmeye döner.
  const sil = satir(page, ad).getByRole("button", { name: `${ad}: Sil` });
  await sil.focus();
  await page.keyboard.press("Enter");
  await expect.poll(() => odaktaMi(pencere(page).getByRole("button", { name: "Vazgeç" }))).toBe(true);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `silme onayı, ${tema}`).toEqual([]);
  }
  await page.keyboard.press("Escape");
  await expect(pencere(page)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, sil), "Esc'den sonra odak Sil'de").toBe(true);

  await page.setViewportSize({ width: 320, height: 700 });
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `dar ekran liste, ${tema}`).toEqual([]);
  }
  expect(await page.locator("main").evaluate((el) => el.scrollWidth - el.clientWidth), "içerik yatay taşmaz").toBeLessThanOrEqual(0);
});

test("AC-13 Kullanıcılar ekranında Rolü değiştir penceresi klavyeyle kullanılır; axe açık/koyu; 320 px", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, ad, SIFRE);
  const dugme = page.getByRole("button", { name: `${ad}: Rolü değiştir` });
  await dugme.focus();
  await page.keyboard.press("Enter");
  const p = page.getByRole("dialog", { name: "Rolü değiştir" });
  await expect.poll(() => odaktaMi(p.getByRole("radio", { name: "Tam yetki" }))).toBe(true);
  // Ok tuşları grupta dolaşır; Süper Admin seçilene kadar yukarı.
  const superAdmin = p.getByRole("radio", { name: "Süper Admin" });
  for (let i = 0; i < 20 && !(await superAdmin.isChecked()); i++) await page.keyboard.press("ArrowUp");
  await expect(superAdmin).toBeChecked();
  await expect(p.getByText("Bu kullanıcı bütün yetkileri ve rol yönetimini alır.")).toBeVisible();
  for (let i = 0; i < 6; i++) {
    await page.keyboard.press("Tab");
    expect(await p.evaluate((d) => d.contains(document.activeElement)), `Tab ${i + 1}: odak pencerede`).toBe(true);
  }
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    expect(await axeIhlalleri(page), `rol penceresi, ${tema}`).toEqual([]);
  }
  await page.setViewportSize({ width: 320, height: 700 });
  const kutu = (await p.boundingBox())!;
  expect(kutu.x + kutu.width, "pencere sağda taşmaz").toBeLessThanOrEqual(320);
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.keyboard.press("Escape");
  await expect(p).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, dugme), "Esc'den sonra odak açan düğmede").toBe(true);
});

test("verify B-1 AC-10 veri gelene kadar Roller ekranında yükleniyor durumu görünür", async ({ page }) => {
  await girisYap(page, EKRAN);

  // Rol tablosu birkaç saniye kilitlenir: liste sorgusu bekler.
  const kilit = sqlInBackground("BEGIN; LOCK TABLE roles IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'roles' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");

  await page.goto(appUrl(EKRAN), { waitUntil: "commit" });
  await expect(page.getByRole("status").filter({ hasText: "Roller yükleniyor…" })).toBeVisible();
  await kilit;
  await expect(page.getByRole("main").getByRole("table")).toBeVisible();
});

test("verify B-2 AC-11 silme işlenirken İşleniyor görünür, düğmeler ve × devre dışı; bitince rol silinir", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  await rolEkle(page, ad);

  await satir(page, ad).getByRole("button", { name: `${ad}: Sil` }).click();
  const kilit = sqlInBackground("BEGIN; LOCK TABLE roles IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'roles' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");
  await pencere(page).getByRole("button", { name: "Sil", exact: true }).click();
  await expect(pencere(page).getByRole("button", { name: "İşleniyor…" })).toBeDisabled();
  await expect(pencere(page).getByRole("button", { name: "Vazgeç" })).toBeDisabled();
  await expect(pencere(page).getByRole("button", { name: "Kapat" })).toBeDisabled();
  await kilit;

  await expect(pencere(page)).toHaveCount(0);
  await expect(satir(page, ad)).toHaveCount(0);
  expect(await sql(`SELECT count(*) FROM roles WHERE name = '${ad}'`)).toBe("0");
});

test("verify B-3 AC-13 pencereler × ile kapanır, değişiklik kaydedilmez ve odak açan düğmeye döner", async ({ page }) => {
  const ad = yeniRolAdi();
  await girisYap(page, EKRAN);
  await rolEkle(page, ad);
  const kapat = () => pencere(page).getByRole("button", { name: "Kapat" }).click();

  await arti(page).click();
  await adAlani(page).fill(`${ad}-x`);
  await kapat();
  await expect(pencere(page)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, arti(page)), "× sonrası odak + düğmesinde").toBe(true);

  const duzenle = satir(page, ad).getByRole("button", { name: `${ad}: Düzenle` });
  await duzenle.click();
  await adAlani(page).fill(`${ad}-x`);
  await kapat();
  await expect(pencere(page)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, duzenle), "× sonrası odak Düzenle'de").toBe(true);

  const sil = satir(page, ad).getByRole("button", { name: `${ad}: Sil` });
  await sil.click();
  await kapat();
  await expect(pencere(page)).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, sil), "× sonrası odak Sil'de").toBe(true);
  expect(await sql(`SELECT count(*) FROM roles WHERE name LIKE '${ad}%'`)).toBe("1");

  // Kullanıcılar ekranında Rolü değiştir penceresi.
  const kullanici = yeniKullaniciAdi();
  await page.goto(appUrl("/kullanicilar"));
  await kullaniciEkleUi(page, kullanici, SIFRE);
  const degistir = page.getByRole("button", { name: `${kullanici}: Rolü değiştir` });
  await degistir.click();
  const p = page.getByRole("dialog", { name: "Rolü değiştir" });
  await p.getByRole("radio", { name: "Yetkisiz" }).check();
  await p.getByRole("button", { name: "Kapat" }).click();
  await expect(p).toHaveCount(0);
  expect(await kapanistanSonraOdakta(page, degistir), "× sonrası odak Rolü değiştir'de").toBe(true);
  expect(await sql(`SELECT r.name FROM users u JOIN roles r ON r.id = u.role_id WHERE u.user_name = '${kullanici}'`)).toBe("Tam yetki");
});
