import { expect, test, type Page } from "@playwright/test";
import { appUrl, cikisYap, girisFormunuDoldur, girisYap, kullaniciEkleUi, sql, sqlInBackground, yeniKullaniciAdi } from "./seed";

// Spec 0004 — AC-7, AC-8, AC-11, R-11: kullanıcı ekleme, pasifleştirme ve kullanıcılar listesi.

const SIFRE = "baslangic-sifresi-123";

/** "Durum" sütunu; satır metni "Pasifleştir" düğmesini de içerdiği için durum yalnızca bu hücreden okunur. */
function durum(page: Page, ad: string) {
  return satir(page, ad).getByRole("cell").nth(2);
}

function satir(page: Page, ad: string) {
  return page.getByRole("row").filter({ has: page.getByRole("cell", { name: ad, exact: true }) });
}

async function girisDene(page: Page, ad: string, sifre: string) {
  await page.goto(appUrl("/giris"));
  await girisFormunuDoldur(page, ad, sifre);
}

test("AC-7 eklenen kullanıcı listede ekleyenle görünür ve başlangıç şifresiyle giriş yapar; AC-11 liste alanları", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");

  await kullaniciEkleUi(page, ad, SIFRE, "Yeni Kişi");

  for (const baslik of ["Kullanıcı adı", "Görünen ad", "Durum", "Son giriş", "Ekleyen", "Eklenme"]) {
    await expect(page.getByRole("columnheader", { name: baslik })).toBeVisible();
  }
  const yeni = satir(page, ad);
  await expect(yeni).toContainText("Yeni Kişi");
  await expect(durum(page, ad)).toHaveText("Aktif");
  await expect(yeni).toContainText("E2E Kullanıcısı");
  await expect(yeni.getByRole("cell").nth(3)).toHaveText("—");
  await expect(satir(page, "e2e-yonetici")).toContainText("Siz");

  await cikisYap(page);
  await girisDene(page, ad, SIFRE);
  await expect(page).toHaveURL(appUrl("/dashboard"));
});

test("AC-7 kurala uymayan alanlar ve alınmış kullanıcı adı alan yanında mesajla reddedilir", async ({ page }) => {
  const alinmis = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, alinmis, SIFRE);
  const form = page.getByRole("form", { name: "Kullanıcı ekle" });

  for (const [ad, sifre, alan, mesaj] of [
    ["ab", SIFRE, "Kullanıcı adı", "3–64 karakter"],
    ["ayşe-yilmaz", SIFRE, "Kullanıcı adı", "yalnızca harf"],
    [yeniKullaniciAdi(), "kisa-sifre", "Başlangıç şifresi", "12–128 karakter"],
    [alinmis.toUpperCase(), SIFRE, "Kullanıcı adı", "zaten kullanılıyor"],
  ] as const) {
    await form.getByLabel("Kullanıcı adı").fill(ad);
    await form.getByLabel("Görünen ad").fill("x");
    await form.getByLabel("Başlangıç şifresi").fill(sifre);
    // Spec 0023, R-6: rol seçilmezse rol hatası da döner ve ad çakışması denetlenmez; kurulum rol seçer (AC-14).
    await form.getByLabel("Rol").selectOption({ label: "Tam yetki" });
    await form.getByRole("button", { name: "Kullanıcı ekle" }).click();

    const alanOgesi = form.getByLabel(alan);
    await expect(alanOgesi).toHaveAttribute("aria-invalid", "true");
    await expect(alanOgesi).toHaveAccessibleDescription(new RegExp(mesaj));
  }
  await expect(page.getByRole("cell", { name: "ab", exact: true })).toHaveCount(0);
});

test("AC-8 pasifleştirilen kullanıcı giriş yapamaz, açık oturumu sonraki işlemde biter, etkinleştirilince giriş yapar", async ({ page, browser }) => {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, ad, SIFRE);

  const digerBaglam = await browser.newContext();
  const diger = await digerBaglam.newPage();
  await girisDene(diger, ad, SIFRE);
  await expect(diger).toHaveURL(appUrl("/dashboard"));

  await satir(page, ad).getByRole("button", { name: `${ad}: Pasifleştir` }).click();
  await satir(page, ad).getByRole("button", { name: "Evet, pasifleştir" }).click();
  // R-11 (review 1, F-03): durum hücresi pasifleştireni ve zamanını da gösterir.
  await expect(durum(page, ad)).toHaveText(/^Pasif\s*E2E Kullanıcısı, \S+/);

  await diger.goto(appUrl("/logs"));
  await expect(diger).toHaveURL((url) => url.pathname === "/giris");
  // Review 1, F-06: backend'in reddettiği oturumun çerezi silinir; giriş ekranında menü görünmez.
  await expect(diger.getByRole("button", { name: "Çıkış yap" })).toHaveCount(0);
  await girisFormunuDoldur(diger, ad, SIFRE);
  await expect(diger.getByRole("form", { name: "Giriş" }).getByRole("alert")).toHaveText("Kullanıcı adı veya şifre hatalı.");

  await satir(page, ad).getByRole("button", { name: `${ad}: Etkinleştir` }).click();
  await satir(page, ad).getByRole("button", { name: "Evet, etkinleştir" }).click();
  await expect(durum(page, ad)).toHaveText("Aktif");
  await girisDene(diger, ad, SIFRE);
  await expect(diger).toHaveURL(appUrl("/dashboard"));
  await digerBaglam.close();
});

test("AC-8 pasifleştirme onayından vazgeçilebilir; kullanıcı kendi satırında pasifleştirme görmez", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, ad, SIFRE);

  await satir(page, ad).getByRole("button", { name: `${ad}: Pasifleştir` }).click();
  await satir(page, ad).getByRole("button", { name: "Vazgeç" }).click();

  await expect(durum(page, ad)).toHaveText("Aktif");
  await expect(satir(page, "e2e-yonetici").getByRole("button")).toHaveCount(0);
});

// Spec 0023 — AC-12: Rol sütunu, rol seçimi ve "Rolü değiştir".

test("AC-12 Süper Admin rol seçmeden kullanıcı ekleyemez; Rol sütunu atanan rolü gösterir", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  const form = page.getByRole("form", { name: "Kullanıcı ekle" });

  await form.getByLabel("Kullanıcı adı").fill(ad);
  await form.getByLabel("Görünen ad").fill("Rolsüz");
  await form.getByLabel("Başlangıç şifresi").fill(SIFRE);
  await form.getByRole("button", { name: "Kullanıcı ekle" }).click();
  const rol = form.getByLabel("Rol");
  await expect(rol).toHaveAttribute("aria-invalid", "true");
  await expect(rol).toHaveAccessibleDescription(/Rol seçin\./);
  await expect(page.getByRole("cell", { name: ad, exact: true })).toHaveCount(0);

  await kullaniciEkleUi(page, ad, SIFRE, "Rollü", "Yetkisiz");
  await expect(page.getByRole("columnheader", { name: "Rol" })).toBeVisible();
  await expect(satir(page, ad).getByRole("cell").nth(6)).toHaveText("Yetkisiz");
});

test("AC-12 Süper Admin başka kullanıcının rolünü değiştirir; Süper Admin seçilince uyarı görünür; kendi satırında düğme yok", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, ad, SIFRE);
  await expect(satir(page, "e2e-yonetici").getByRole("button", { name: /Rolü değiştir/ })).toHaveCount(0);

  const dugme = satir(page, ad).getByRole("button", { name: `${ad}: Rolü değiştir` });
  await dugme.click();
  const pencere = page.getByRole("dialog", { name: "Rolü değiştir" });
  await expect(pencere.getByRole("radio", { name: "Tam yetki" })).toBeChecked();
  const uyari = pencere.getByText("Bu kullanıcı bütün yetkileri ve rol yönetimini alır.");
  await expect(uyari).toHaveCount(0);
  await pencere.getByRole("radio", { name: "Süper Admin" }).check();
  await expect(uyari).toBeVisible();

  await pencere.getByRole("radio", { name: "Yetkisiz" }).check();
  await expect(uyari).toHaveCount(0);
  await pencere.getByRole("button", { name: "Kaydet" }).click();
  await expect(pencere).toBeHidden();
  await expect(dugme).toBeFocused();
  await expect(satir(page, ad).getByRole("cell").nth(6)).toHaveText("Yetkisiz");
});

/** "Rolü değiştir" penceresini açar. */
async function rolPenceresiniAc(page: Page, ad: string) {
  await satir(page, ad).getByRole("button", { name: `${ad}: Rolü değiştir` }).click();
  const pencere = page.getByRole("dialog", { name: "Rolü değiştir" });
  await expect(pencere).toBeVisible();
  return pencere;
}

test("review 1 F-6 seçilen rol bu arada silinmişse pencere Seçilen rol bulunamadı gösterir; yeniden açılınca rol listede yok", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  const rol = `e2e-rol-${ad}`.slice(0, 50);
  await sql(`INSERT INTO roles (id, name, normalized_name, is_super_admin, permissions, created_at) VALUES (gen_random_uuid(), '${rol}', '${rol.toUpperCase()}', false, ARRAY[]::text[], now())`);
  try {
    await girisYap(page, "/kullanicilar");
    await kullaniciEkleUi(page, ad, SIFRE);
    let pencere = await rolPenceresiniAc(page, ad);
    await pencere.getByRole("radio", { name: rol }).check();
    await sql(`DELETE FROM roles WHERE name = '${rol}'`);
    await pencere.getByRole("button", { name: "Kaydet" }).click();
    await expect(pencere.getByRole("alert")).toHaveText("Seçilen rol bulunamadı.");
    await expect(pencere).toBeVisible();
    await pencere.getByRole("button", { name: "Vazgeç" }).click();

    pencere = await rolPenceresiniAc(page, ad);
    await expect(pencere.getByRole("radio", { name: rol })).toHaveCount(0);
    await expect(pencere.getByRole("radio", { name: "Tam yetki" })).toBeChecked();
  } finally {
    await sql(`DELETE FROM roles WHERE name = '${rol}'`);
  }
});

test("review 2 R2-3 Kullanıcı ekle: seçilen rol bu arada silinmişse Seçilen rol bulunamadı ve rol listeden kalkar", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  const rol = `e2e-rol-${ad}`.slice(0, 50);
  await sql(`INSERT INTO roles (id, name, normalized_name, is_super_admin, permissions, created_at) VALUES (gen_random_uuid(), '${rol}', '${rol.toUpperCase()}', false, ARRAY[]::text[], now())`);
  try {
    await girisYap(page, "/kullanicilar");
    const form = page.getByRole("form", { name: "Kullanıcı ekle" });
    await form.getByLabel("Kullanıcı adı").fill(ad);
    await form.getByLabel("Görünen ad").fill("Arada");
    await form.getByLabel("Başlangıç şifresi").fill(SIFRE);
    await form.getByLabel("Rol").selectOption({ label: rol });
    await sql(`DELETE FROM roles WHERE name = '${rol}'`);
    await form.getByRole("button", { name: "Kullanıcı ekle" }).click();

    await expect(form.getByLabel("Rol")).toHaveAccessibleDescription(/Seçilen rol bulunamadı\./);
    await expect(form.getByLabel("Rol").getByRole("option", { name: rol })).toHaveCount(0);
    await expect(page.getByRole("cell", { name: ad, exact: true })).toHaveCount(0);
  } finally {
    await sql(`DELETE FROM roles WHERE name = '${rol}'`);
  }
});

test("review 1 F-7 Rolü değiştir: kaydedilirken Kaydediliyor ve düğmeler devre dışı; sistem yanıt vermezse genel hata, pencere açık, rol değişmez", async ({ page }) => {
  const ad = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, ad, SIFRE);

  let pencere = await rolPenceresiniAc(page, ad);
  await pencere.getByRole("radio", { name: "Yetkisiz" }).check();
  const kilit = sqlInBackground("BEGIN; LOCK TABLE roles IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'roles' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");
  await pencere.getByRole("button", { name: "Kaydet" }).click();
  await expect(pencere.getByRole("button", { name: "Kaydediliyor…" })).toBeDisabled();
  await expect(pencere.getByRole("button", { name: "Vazgeç" })).toBeDisabled();
  await kilit;
  await expect(pencere).toBeHidden();
  await expect(satir(page, ad).getByRole("cell").nth(6)).toHaveText("Yetkisiz");

  pencere = await rolPenceresiniAc(page, ad);
  await pencere.getByRole("radio", { name: "Tam yetki" }).check();
  await sql("ALTER TABLE roles RENAME TO roles_e2e_ariza");
  try {
    await pencere.getByRole("button", { name: "Kaydet" }).click();
    await expect(pencere.getByRole("alert")).toHaveText("İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.");
    await expect(pencere).toBeVisible();
  } finally {
    await sql("ALTER TABLE roles_e2e_ariza RENAME TO roles");
  }
  await pencere.getByRole("button", { name: "Vazgeç" }).click();
  // Review 2 R2-2: hata yolunda liste yenilenmez; rolün değişmediği yeniden yüklenen sayfadan okunur.
  await page.reload();
  await expect(satir(page, ad).getByRole("cell").nth(6)).toHaveText("Yetkisiz");
});

test("AC-12 Süper Admin olmayan kullanıcı Rol sütununu görür; rol seçimi ve Rolü değiştir yoktur, Yetkisiz notu görünür", async ({ page }) => {
  const yonetici = yeniKullaniciAdi();
  await girisYap(page, "/kullanicilar");
  await kullaniciEkleUi(page, yonetici, SIFRE, "Tam Yetkili", "Tam yetki");
  await cikisYap(page);

  await girisDene(page, yonetici, SIFRE);
  await expect(page).toHaveURL(appUrl("/dashboard"));
  await page.goto(appUrl("/kullanicilar"));
  const form = page.getByRole("form", { name: "Kullanıcı ekle" });
  await expect(page.getByRole("columnheader", { name: "Rol" })).toBeVisible();
  await expect(form.getByLabel("Rol")).toHaveCount(0);
  await expect(form).toContainText("Yeni kullanıcı 'Yetkisiz' rolüyle eklenir; rolü Süper Admin atar.");
  await expect(page.getByRole("button", { name: /Rolü değiştir/ })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Roller" })).toHaveCount(0);

  const yeni = yeniKullaniciAdi();
  await form.getByLabel("Kullanıcı adı").fill(yeni);
  await form.getByLabel("Görünen ad").fill("Yetkisiz Kişi");
  await form.getByLabel("Başlangıç şifresi").fill(SIFRE);
  await form.getByRole("button", { name: "Kullanıcı ekle" }).click();
  await expect(satir(page, yeni).getByRole("cell").nth(6)).toHaveText("Yetkisiz");
});

test("AC-11 veri gelene kadar kullanıcılar ekranında yükleniyor durumu görünür", async ({ page }) => {
  await girisYap(page, "/kullanicilar");

  // Tablo birkaç saniye kilitlenir: oturum doğrulaması ve liste sorgusu bekler.
  const kilit = sqlInBackground("BEGIN; LOCK TABLE users IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'users' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");

  await page.goto(appUrl("/kullanicilar"), { waitUntil: "commit" });
  await expect(page.getByText("Kullanıcılar yükleniyor…")).toBeVisible();
  await kilit;
  await expect(page.getByRole("table")).toBeVisible();
});
