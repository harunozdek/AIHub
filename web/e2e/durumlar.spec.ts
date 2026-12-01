import { randomUUID } from "node:crypto";
import { execFileSync } from "node:child_process";
import { expect, test } from "@playwright/test";
import { appUrl, DOCKER_CLI_TIMEOUT_MS, girisYap, kayitEkle, saatOnce, sql, sqlInBackground, yeniServisAdi } from "./seed";

// Spec 0002 — AC-9: liste ve ayrıntı ekranlarının durumları. Spec 0004 — AC-11 ve Spec 0005 — AC-10:
// kullanıcılar ve izlenen uygulamalar ekranlarının durumları.

test("@bos-depo hiç kayıt yokken 'Henüz log kaydı yok' görünür", async ({ page }) => {
  await girisYap(page, "/logs");

  await expect(page.getByText("Henüz log kaydı yok")).toBeVisible();
  await expect(page.getByRole("table")).toHaveCount(0);
});

// Spec 0005, AC-10 ve Spec 0014, CB-1, CB-3: depoda izlenen uygulama yokken yalnızca boş durum görünür; ekleme formu ve
// bir forma ya da başka bir ekrana yönlendiren açıklama yoktur. Spec 0016 (Supersedes 0014 CB-1, CB-3): başlık satırında
// "Uygulama ekle" (+) düğmesi vardır; pencere kapalıyken form ve alan yoktur.
test("@bos-depo hiç izlenen uygulama yokken yalnızca 'Henüz izlenen uygulama yok' görünür; ekleme formu ve yönlendirme yok", async ({ page }) => {
  await girisYap(page, "/izlenen-uygulamalar");

  const bos = page.getByRole("main").getByRole("status").filter({ hasText: "Henüz izlenen uygulama yok" });
  await expect(bos).toBeVisible();
  await expect(bos).toHaveText("Henüz izlenen uygulama yok");
  await expect(page.getByRole("form", { name: "Uygulama ekle" })).toHaveCount(0);
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(page.getByRole("main").getByRole("button", { name: "Uygulama ekle", exact: true })).toBeVisible();
  await expect(page.getByRole("main").getByRole("textbox")).toHaveCount(0);
  await expect(page.getByRole("main").getByRole("link")).toHaveCount(0);
  await expect(page.getByRole("table")).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Durum dağılımı", exact: true })).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Ayakta", exact: true })).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Down", exact: true })).toHaveCount(0);
});

// Review 1, F-05: kayıt var ama hepsi son 24 saatten eski. "Filtreleri temizle" burada çıkmaz bir yol olurdu.
test("@bos-depo filtre yokken son 24 saatte kayıt yoksa daha eski aralık seçme yolu gösterilir", async ({ page }) => {
  await kayitEkle({ servis: yeniServisAdi(), alinma: saatOnce(48), message: "eski-kayit" });
  await girisYap(page, "/logs");

  await expect(page.getByText("Son 24 saatte kayıt yok")).toBeVisible();
  await expect(page.getByText("Bu filtrelere uyan kayıt yok")).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Filtreleri temizle" })).toHaveCount(0);
  await expect(page.getByText("Daha eski kayıtlar için Başlangıç ve Bitiş alanlarından bir aralık seçin.")).toBeVisible();
});

test("filtreye uyan kayıt yoksa mesaj ve 'filtreleri temizle' görünür", async ({ page }) => {
  const servis = yeniServisAdi();
  await kayitEkle({ servis, alinma: saatOnce(1), level: "Error" });
  await girisYap(page, `/logs?service=${servis}&level=Critical`);

  await expect(page.getByText("Bu filtrelere uyan kayıt yok")).toBeVisible();
  await page.getByRole("link", { name: "Filtreleri temizle" }).click();
  await expect(page).toHaveURL(appUrl("/logs"));
});

test("var olmayan ve bozuk kimlik 'kayıt bulunamadı' gösterir", async ({ page }) => {
  await girisYap(page, `/logs/${randomUUID()}`);
  await expect(page.getByRole("heading", { name: "Kayıt bulunamadı" })).toBeVisible();

  await page.goto(appUrl("/logs/bozuk-kimlik"));
  await expect(page.getByRole("heading", { name: "Kayıt bulunamadı" })).toBeVisible();
});

test("veri gelene kadar liste ve ayrıntıda yükleniyor durumu görünür", async ({ page }) => {
  const servis = yeniServisAdi();
  const id = await kayitEkle({ servis, alinma: saatOnce(1), message: `kayit-${servis}` });
  await girisYap(page, `/logs?service=${servis}`);

  for (const [adres, yukleniyor, sonra] of [
    [`/logs?service=${servis}&level=Error`, "Loglar yükleniyor…", page.getByRole("table")],
    [`/logs/${id}`, "Kayıt yükleniyor…", page.getByRole("heading", { name: "Log ayrıntısı" })],
  ] as const) {
    // Tablo birkaç saniye kilitlenir: sorgu bekler, sayfa bu sürede yükleniyor durumunu gösterir.
    const kilit = sqlInBackground("BEGIN; LOCK TABLE log_entries IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
    await expect
      .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'log_entries' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
      .toBe("1");

    await page.goto(appUrl(adres), { waitUntil: "commit" });
    await expect(page.getByText(yukleniyor)).toBeVisible();
    await kilit;
    await expect(sonra).toBeVisible();
  }
});

// Spec 0005, AC-10: sorgu beklerken izlenen uygulamalar ekranı yükleniyor durumunu gösterir.
test("veri gelene kadar izlenen uygulamalar ekranında yükleniyor durumu görünür", async ({ page }) => {
  await girisYap(page, "/izlenen-uygulamalar");

  const kilit = sqlInBackground("BEGIN; LOCK TABLE monitored_apps IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(3); COMMIT;");
  await expect
    .poll(() => sql("SELECT count(*) FROM pg_locks l JOIN pg_class c ON c.oid = l.relation WHERE c.relname = 'monitored_apps' AND l.mode = 'AccessExclusiveLock' AND l.granted"))
    .toBe("1");

  await page.goto(appUrl("/izlenen-uygulamalar"), { waitUntil: "commit" });
  await expect(page.getByText("İzlenen uygulamalar yükleniyor…")).toBeVisible();
  // Spec 0014, CB-1: yükleniyor hâlinde de ekleme formu yoktur.
  await expect(page.getByRole("form", { name: "Uygulama ekle" })).toHaveCount(0);
  await expect(page.getByRole("main").getByRole("textbox")).toHaveCount(0);
  await kilit;
  await expect(page.getByRole("heading", { name: "İzlenen uygulamalar" })).toBeVisible();
});

test("@ariza okuma arızasında anlaşılır mesaj ve 'yeniden dene' görünür, iç ayrıntı görünmez", async ({ page }) => {
  const servis = yeniServisAdi();
  const id = await kayitEkle({ servis, alinma: saatOnce(1) });
  await girisYap(page, `/logs?service=${servis}`);

  // Depo durur: bu proje en son koşar, sonraki hiçbir test depoya ihtiyaç duymaz.
  execFileSync("docker", ["stop", process.env.E2E_PG_CONTAINER!], { timeout: DOCKER_CLI_TIMEOUT_MS });

  for (const adres of [`/logs?service=${servis}`, `/logs/${id}`]) {
    await page.goto(appUrl(adres));

    const hata = page.getByRole("alert").filter({ hasText: "Loglar şu anda okunamıyor." });
    await expect(hata).toBeVisible();
    const metin = await page.locator("body").innerText();
    for (const ic of ["aihub-e2e", "Host=", "Npgsql", "Exception", "   at ", "5432", "localhost"]) {
      expect(metin).not.toContain(ic);
    }

    await hata.getByRole("button", { name: "Yeniden dene" }).click();
    await expect(hata).toBeVisible();
  }

  // Spec 0004, AC-11: kullanıcılar ekranı da arızada anlaşılır mesaj ve "yeniden dene" gösterir.
  await page.goto(appUrl("/kullanicilar"));
  const kullaniciHatasi = page.getByRole("alert").filter({ hasText: "Kullanıcılar şu anda okunamıyor." });
  await expect(kullaniciHatasi).toBeVisible();
  const metin = await page.locator("body").innerText();
  for (const ic of ["aihub-e2e", "Host=", "Npgsql", "Exception", "   at ", "5432", "localhost"]) {
    expect(metin).not.toContain(ic);
  }
  await kullaniciHatasi.getByRole("button", { name: "Yeniden dene" }).click();
  await expect(kullaniciHatasi).toBeVisible();

  // Spec 0005, AC-10: izlenen uygulamalar ekranı da arızada anlaşılır mesaj ve "yeniden dene" gösterir.
  await page.goto(appUrl("/izlenen-uygulamalar"));
  const izlemeHatasi = page.getByRole("alert").filter({ hasText: "İzlenen uygulamalar şu anda okunamıyor." });
  await expect(izlemeHatasi).toBeVisible();
  const izlemeMetni = await page.locator("body").innerText();
  for (const ic of ["aihub-e2e", "Host=", "Npgsql", "Exception", "   at ", "5432", "localhost"]) {
    expect(izlemeMetni).not.toContain(ic);
  }
  await izlemeHatasi.getByRole("button", { name: "Yeniden dene" }).click();
  await expect(izlemeHatasi).toBeVisible();
});
