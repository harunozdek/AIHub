import { createHash, randomBytes, randomUUID } from "node:crypto";
import { expect, type Page } from "@playwright/test";
import { sealData } from "iron-session";
import { Pool } from "pg";
import { E2E_KULLANICI, E2E_SIFRE } from "./kimlik";

/**
 * e2e verisi ve ortak adımlar. Kayıtlar kuyruğu atlayıp doğrudan depoya yazılır: alınma zamanı testin
 * kontrolündedir. SQL, container'ın açık portuna `pg` istemcisiyle gider.
 * Her test kendi benzersiz servis adıyla çalışır.
 */
export function appUrl(path = "/"): string {
  return new URL(path, process.env.E2E_APP_URL).href;
}

export function yeniServisAdi(): string {
  return `e2e-${randomUUID().slice(0, 12)}`;
}

/** Sorgu ve bağlantı üst sınırı: takılan bir çağrı testi açık bir hatayla düşürür, koşuyu asılı bırakmaz. */
const SQL_TIMEOUT_MS = 30_000;

/**
 * Testlerin veritabanı bağlantısı: container'ın açık portuna doğrudan bağlanır. SQL eskiden her seferinde
 * `docker exec psql` ile koşardı; Docker Desktop'ta bu çağrıların bir kısmı onlarca saniye takılıyor ve
 * rastgele bir testi düşürüyordu (R-03). Havuz worker başına bir kez kurulur; boştayken süreç kapanabilir.
 */
let havuz: Pool | undefined;

function baglanti(): Pool {
  if (!havuz) {
    havuz = new Pool({
      connectionString: process.env.E2E_PG_URL,
      max: 4,
      allowExitOnIdle: true,
      connectionTimeoutMillis: SQL_TIMEOUT_MS,
      query_timeout: SQL_TIMEOUT_MS,
    });
    // Boştaki bağlantının kopması (ör. @ariza PostgreSQL'i durdurur) worker'ı düşürmez; sorgular hatayla döner.
    havuz.on("error", () => {});
  }
  return havuz;
}

/** Docker CLI çağrılarının üst sınırı (ör. @ariza'da container'ı durdurmak; R-03). */
export const DOCKER_CLI_TIMEOUT_MS = 30_000;

/** Sonucu psql `-tA` biçiminde döndürür: satırlar alt alta, sütunlar `|` ile ayrılmış. */
export async function sql(statement: string): Promise<string> {
  const { rows } = await baglanti().query({ text: statement, rowMode: "array" });
  return rows.map((row: unknown[]) => row.join("|")).join("\n");
}

/** Arka planda koşan SQL (ör. tabloyu birkaç saniye kilitlemek); bittiğinde çözülür. Birden çok deyim içerebilir. */
export async function sqlInBackground(statement: string): Promise<void> {
  await baglanti().query(statement);
}

/** Metni SQL'e değiştirmeden taşır: içerik ne olursa olsun kapanmayan, rastgele etiketli dolar tırnağı. */
function literal(value: string | null | undefined): string {
  if (value === null || value === undefined) return "NULL";
  const tag = `$q${randomBytes(6).toString("hex")}$`;
  return `${tag}${value}${tag}`;
}

export type Kayit = {
  servis: string;
  alinma: Date;
  level?: string;
  message?: string;
  exceptionType?: string | null;
  stackTrace?: string | null;
  metadata?: unknown;
  kaynakZamani?: Date | null;
};

export async function kayitEkle(k: Kayit): Promise<string> {
  return sql(
    "INSERT INTO log_entries (id, service_name, level, message, exception_type, stack_trace, metadata, occurred_at, received_at) VALUES (" +
      [
        "gen_random_uuid()",
        literal(k.servis),
        literal(k.level ?? "Error"),
        literal(k.message ?? "m"),
        literal(k.exceptionType),
        literal(k.stackTrace),
        k.metadata === undefined ? "NULL" : `${literal(JSON.stringify(k.metadata))}::jsonb`,
        k.kaynakZamani ? `${literal(k.kaynakZamani.toISOString())}::timestamptz` : "NULL",
        `${literal(k.alinma.toISOString())}::timestamptz`,
      ].join(", ") +
      ") RETURNING id",
  );
}

/** `adet` kaydı dakikada bir, en yenisi `enYeni` olacak şekilde yükler. */
export async function kayitlarEkle(servis: string, adet: number, enYeni: Date): Promise<void> {
  await sql(
    `INSERT INTO log_entries (id, service_name, level, message, received_at)
     SELECT gen_random_uuid(), ${literal(servis)}, 'Error', 'kayıt ' || i, ${literal(enYeni.toISOString())}::timestamptz - i * interval '1 minute'
     FROM generate_series(0, ${adet - 1}) AS i`,
  );
}

export function saatOnce(saat: number): Date {
  return new Date(Date.now() - saat * 3_600_000);
}

/** Giriş ekranından formla giriş yapar ve panelde istenen adrese döner (Spec 0004, AC-2). */
export async function girisYap(page: Page, hedef = "/logs"): Promise<void> {
  await page.goto(appUrl(hedef));
  await girisFormunuDoldur(page);
  await expect(page).toHaveURL(ayniAdres(hedef));
}

/** Kodlamadan bağımsız adres karşılaştırması: `:` ile `%3A` aynı sorgu değeridir. */
export function ayniAdres(hedef: string): (url: URL) => boolean {
  const beklenen = new URL(appUrl(hedef));
  return (url) =>
    url.origin === beklenen.origin &&
    url.pathname === beklenen.pathname &&
    new URLSearchParams(url.search).toString() === new URLSearchParams(beklenen.search).toString();
}

/** Giriş ekranındaki formu doldurur (Spec 0004); varsayılan hesap açılışta oluşan ilk yöneticidir. */
export async function girisFormunuDoldur(page: Page, kullanici = E2E_KULLANICI, sifre = E2E_SIFRE): Promise<void> {
  await expect(page).toHaveURL((url) => url.pathname === "/giris");
  await page.getByLabel("Kullanıcı adı").fill(kullanici);
  await page.getByLabel("Şifre").fill(sifre);
  await page.getByRole("button", { name: "Giriş yap" }).click();
}

/** Sunucunun göreceği biçimde, süresi dolmuş bir oturum çerezi (Spec 0004, R-10: yenileme yok). */
export async function suresiDolmusOturum(): Promise<string> {
  return sealData(
    { accessToken: "suresi-dolmus", expiresAt: Math.floor(Date.now() / 1000) - 60 },
    { password: process.env.E2E_SESSION_SECRET!, ttl: 0 },
  );
}

/**
 * Kullanıcılar ekranından kullanıcı ekler. e2e girişi Süper Admin'dir; Spec 0023 R-6 ile rol seçimi zorunludur. Varsayılan
 * "Tam yetki": eklenen kullanıcının erişimi 0023'ten önceki gibi kalır (AC-14).
 */
export async function kullaniciEkleUi(page: Page, ad: string, sifre: string, gorunenAd = `Görünen ${ad}`, rol = "Tam yetki"): Promise<void> {
  await page.goto(appUrl("/kullanicilar"));
  const form = page.getByRole("form", { name: "Kullanıcı ekle" });
  await form.getByLabel("Kullanıcı adı").fill(ad);
  await form.getByLabel("Görünen ad").fill(gorunenAd);
  await form.getByLabel("Başlangıç şifresi").fill(sifre);
  await form.getByLabel("Rol").selectOption({ label: rol });
  await form.getByRole("button", { name: "Kullanıcı ekle" }).click();
  await expect(form.getByText(`${ad} eklendi.`)).toBeVisible();
}

export async function cikisYap(page: Page): Promise<void> {
  await page.getByRole("button", { name: "Çıkış yap" }).click();
  await expect(page.getByRole("status")).toContainText("Çıkış yaptınız.");
}

/** Benzersiz ve kurala uyan kullanıcı adı (3–64 karakter, ASCII). */
export function yeniKullaniciAdi(): string {
  return `k-${randomUUID().slice(0, 12)}`;
}

// --- Spec 0005: sahte sağlık sunucusu ve izlenen uygulamalar ---------------------------------------

/** Sahte sağlık sunucusunda bir yolun adresi (global-setup başlatır). */
export function saglikAdresi(yol: string): string {
  return new URL(yol, process.env.E2E_SAGLIK_URL).href;
}

/** O yolun yanıt kodunu ve gecikmesini (ms) ayarlar. */
export async function saglikAyarla(yol: string, kod: number, gecikme = 0): Promise<void> {
  const url = new URL("/__ayarla", process.env.E2E_SAGLIK_URL);
  url.search = new URLSearchParams({ yol, kod: String(kod), gecikme: String(gecikme) }).toString();
  expect((await fetch(url)).status).toBe(204);
}

/** Testler izlenen uygulamaları paylaşmaz: Down kalan bir uygulamanın uyarısı başka testin ekranına düşmesin. */
export async function izlemeleriTemizle(): Promise<void> {
  await sql("DELETE FROM monitored_apps");
}

/** e2e kullanıcısının backend token'ı; worker başına bir kez alınır, süresi dolmadan yenilenir. */
let apiOturumu: { token: string; bitis: number } | undefined;

async function apiTokeni(): Promise<string> {
  if (apiOturumu && apiOturumu.bitis - Date.now() > 60_000) return apiOturumu.token;
  const yanit = await fetch(new URL("/api/auth/login", process.env.E2E_API_URL), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ userName: E2E_KULLANICI, password: E2E_SIFRE }),
  });
  expect(yanit.status, "e2e kullanıcısının API girişi").toBe(200);
  const { token, expiresAt } = (await yanit.json()) as { token: string; expiresAt: string };
  apiOturumu = { token, bitis: Date.parse(expiresAt) };
  return token;
}

/**
 * Uygulamayı backend'in ekleme ucuyla izlemeye alır, sonra "İzlenen uygulamalar" ekranını açıp uygulamanın görünmesini
 * bekler; oturum açık olmalıdır. Veri API ile hazırlanır (plan 0014 risk 1; ekleme penceresi Spec 0016 testlerinde sınanır): veri gerçek kurallardan
 * (teklik, adres doğrulama) geçer, SQL ile tabloya yazılmaz.
 */
export async function uygulamaEkle(page: Page, ad: string, adres: string): Promise<void> {
  const yanit = await fetch(new URL("/api/monitored-apps", process.env.E2E_API_URL), {
    method: "POST",
    headers: { "Content-Type": "application/json", Authorization: `Bearer ${await apiTokeni()}` },
    body: JSON.stringify({ serviceName: ad, healthUrl: adres }),
  });
  expect(yanit.status, `${ad} izlemeye alınır: ${await yanit.clone().text()}`).toBe(201);
  await page.goto(appUrl("/izlenen-uygulamalar"));
  await expect(uygulamaOgesi(page, ad)).toBeVisible();
}

// --- Spec 0012: izlenen uygulamalar ekranı iki bölümdür -------------------------------------------------------------

/** "Ayakta" ya da "Down" bölümü (bölge adı sabit; başlık sayıyı da yazar). */
export function izlemeBolumu(page: Page, ad: "Ayakta" | "Down") {
  return page.getByRole("region", { name: ad, exact: true });
}

/** Uygulamanın "Ayakta" bölümündeki satırı: geniş ekranda tablo satırı, dar ekranda kart (Review 2 B-3). */
export function ayaktaSatiri(page: Page, ad: string) {
  const bolum = izlemeBolumu(page, "Ayakta");
  return bolum
    .getByRole("row")
    .filter({ has: page.getByRole("cell", { name: ad, exact: true }) })
    .or(bolum.getByRole("listitem").filter({ has: page.getByText(ad, { exact: true }) }));
}

/** Uygulamanın "Down" bölümündeki kartı. */
export function downKarti(page: Page, ad: string) {
  return izlemeBolumu(page, "Down").getByRole("listitem").filter({ has: page.getByText(ad, { exact: true }) });
}

/** Uygulamanın ekrandaki öğesi, hangi bölümde olursa olsun. */
export function uygulamaOgesi(page: Page, ad: string) {
  return ayaktaSatiri(page, ad).or(downKarti(page, ad));
}

/** Ekranda yazan durum: Down bölümündeyse "Down", Ayakta bölümündeyse satırın durum metni; yoksa null. */
export async function uygulamaDurumu(page: Page, ad: string): Promise<string | null> {
  if ((await downKarti(page, ad).count()) > 0) return "Down";
  const satir = ayaktaSatiri(page, ad);
  if ((await satir.count()) === 0) return null;
  // Tabloda ilk hücre, kartta başlık satırının ilk metni durumdur.
  const durum = (await satir.getByRole("cell").count()) > 0 ? satir.getByRole("cell").first() : satir.locator("p").first().locator("span").first();
  return (await durum.textContent())?.trim() ?? null;
}

/** Ekran 10 sn'de bir kendiliğinden güncellenir (Spec 0012, CB-6): durum sayfa yenilenmeden beklenir. */
export async function durumuBekle(page: Page, ad: string, durum: string, timeout = 25_000): Promise<void> {
  await expect.poll(() => uygulamaDurumu(page, ad), { timeout }).toBe(durum);
}

// --- Spec 0013: durum dağılımı grafiği ------------------------------------------------------------------------------

/** "Durum dağılımı" bölümü. */
export function dagilimBolumu(page: Page) {
  return page.getByRole("region", { name: "Durum dağılımı", exact: true });
}

/** Açıklamadaki sayılar, halkanın ortasındaki toplam ve bölüm başlıklarındaki sayılar; aynı anda okunur. */
export type DagilimOzeti = { up: number; down: number; unknown: number; toplam: number; baslikAyakta: number; baslikDown: number };

/**
 * Sayfaya her yüklemede kurulur: `window.__dagilim.oku()` grafiğin ve başlıkların sayılarını tek seferde okur (grafik
 * yoksa null). Gözlemci her DOM değişikliğinde okur ve açıklamanın başlıklarla ya da toplamla çeliştiği her anı
 * `window.__dagilim.celiskiler`'e yazar (Spec 0013, CB-3: "hiçbir an çelişmez"). Kayıtlar sayfa yüklenince sıfırlanır.
 */
export async function dagilimIzle(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const sayiOku = (metin: string | null | undefined) => Number((metin ?? "").replace(/\D/g, ""));
    const oku = () => {
      const bolum = document.querySelector('section[aria-label="Durum dağılımı"]');
      if (!bolum) return null;
      const adet = (durum: string) => sayiOku(bolum.querySelector(`li[data-durum="${durum}"] [data-adet]`)?.textContent);
      const baslik = (ad: string) => sayiOku(document.querySelector(`section[aria-label="${ad}"] h2`)?.textContent);
      return {
        up: adet("Up"),
        down: adet("Down"),
        unknown: adet("Unknown"),
        toplam: sayiOku(bolum.querySelector('[role="img"] [data-toplam]')?.textContent),
        baslikAyakta: baslik("Ayakta"),
        baslikDown: baslik("Down"),
      };
    };
    const celiskiler: unknown[] = [];
    (window as unknown as { __dagilim: unknown }).__dagilim = { oku, celiskiler };
    const denetle = () => {
      const o = oku();
      if (o && (o.up + o.unknown !== o.baslikAyakta || o.down !== o.baslikDown || o.up + o.down + o.unknown !== o.toplam)) celiskiler.push(o);
    };
    document.addEventListener("DOMContentLoaded", () =>
      new MutationObserver(denetle).observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true }),
    );
  });
}

/** `dagilimIzle` kurulmuş sayfada grafiğin ve başlıkların sayıları (grafik yoksa null). */
export async function dagilimOzeti(page: Page): Promise<DagilimOzeti | null> {
  return page.evaluate(() => (window as unknown as { __dagilim: { oku: () => DagilimOzeti | null } }).__dagilim.oku());
}

/** Sayfa son yüklendiğinden beri açıklamanın başlıklarla ya da toplamla çeliştiği anlar. */
export async function dagilimCeliskileri(page: Page): Promise<unknown[]> {
  return page.evaluate(() => (window as unknown as { __dagilim: { celiskiler: unknown[] } }).__dagilim.celiskiler);
}

export type DagilimDilimi = { durum: string; baslangic: number; uzunluk: number; renk: string };

/**
 * Halkanın dilimleri, çizim sırasıyla: durum, halkadaki başlangıç noktası (`stroke-dashoffset`'in tersi), çizilen
 * uzunluk (çevre birimi) ve hesaplanan renk.
 */
export async function dagilimDilimleri(page: Page): Promise<DagilimDilimi[]> {
  return dagilimBolumu(page)
    .locator("[role=img] svg circle")
    .evaluateAll((els) =>
      els.map((e) => ({
        durum: e.getAttribute("data-durum") ?? "",
        baslangic: -parseFloat(e.getAttribute("stroke-dashoffset") ?? "0"),
        uzunluk: parseFloat((e.getAttribute("stroke-dasharray") ?? "0").split(" ")[0]),
        renk: getComputedStyle(e).stroke,
      })),
    );
}

/** Halkanın çevresi (r = 48, `durum-dagilimi.tsx`). */
export const HALKA_CEVRESI = 2 * Math.PI * 48;

/**
 * Her dilimin bitişinden sonraki dilimin başlangıcına kadar kalan boşluk (çevre birimi); sonuncusu son dilimden halkayı
 * dolaşıp ilk dilime kadar. Dilimler halkayı ardışık paylaşıyorsa hepsi aynı boşluktur; üst üste ya da sırasız
 * çizilen dilimlerde negatif ya da farklı çıkar (Spec 0013, CB-1 ve CB-5; Review 1 F-2).
 */
export function dilimAraliklari(dilimler: DagilimDilimi[]): number[] {
  return dilimler.map((d, i) => {
    const sonraki = i + 1 < dilimler.length ? dilimler[i + 1].baslangic : dilimler[0].baslangic + HALKA_CEVRESI;
    return sonraki - (d.baslangic + d.uzunluk);
  });
}

// --- Spec 0017: log kaynakları ve API anahtarları ---------------------------------------------------------------------

/**
 * Testler log kaynaklarını paylaşmaz. Elle eklenen (kaynaksız) anahtarlar da silinir; e2e'de başka anahtar kullanan test
 * yoktur. Kayıtlar kendi benzersiz ServiceName'leriyle kalır, silinmez.
 */
export async function kaynaklariTemizle(): Promise<void> {
  await sql("DELETE FROM log_sources");
  await sql("DELETE FROM service_api_keys");
}

/** Anahtarla log gönderir (Spec 0001; `X-Api-Key`); yanıt kodunu döndürür. Gövdedeki serviceName okunmaz (0001 R-2). */
export async function anahtarlaGonder(anahtar: string, message: string, govdeServisi?: string): Promise<number> {
  const yanit = await fetch(new URL("/api/logs", process.env.E2E_API_URL), {
    method: "POST",
    headers: { "Content-Type": "application/json", "X-Api-Key": anahtar },
    body: JSON.stringify({ level: "Info", message, ...(govdeServisi ? { serviceName: govdeServisi } : {}) }),
  });
  await yanit.body?.cancel();
  return yanit.status;
}

/** Mesajı taşıyan kaydın saklandığı ServiceName (kuyruktan sonra yazılır; yoksa boş). */
export async function kaydinServisi(message: string): Promise<string> {
  return sql(`SELECT service_name FROM log_entries WHERE message = ${literal(message)}`);
}

/** Bu spec'ten önce elle eklenmiş anahtar gibi: tabloya hash'iyle yazılır (Spec 0017, R-5). Ham anahtarı döndürür. */
export async function elleAnahtarEkle(servis: string): Promise<string> {
  const ham = `aih_${randomBytes(24).toString("hex")}`;
  const hash = createHash("sha256").update(ham, "utf8").digest("hex");
  await sql(`INSERT INTO service_api_keys (id, service_name, key_hash, created_at) VALUES (gen_random_uuid(), ${literal(servis)}, decode('${hash}', 'hex'), now())`);
  return ham;
}

/** Aktarılmış kaynak gibi: ekleyen ve anahtar işlemini yapan "Sistem" (boş kimlik; Spec 0017, R-5). */
export async function aktarilmisKaynakEkle(servis: string): Promise<void> {
  const sistem = "00000000-0000-0000-0000-000000000000";
  await sql(
    `INSERT INTO log_sources (id, service_name, created_at, created_by, key_action, key_action_at, key_action_by)
     VALUES (gen_random_uuid(), ${literal(servis)}, now() - interval '1 day', '${sistem}', 'Generated', now() - interval '1 day', '${sistem}')`,
  );
}
