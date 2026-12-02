import { NextResponse, type NextRequest } from "next/server";
import { SESSION_COOKIE, unsealSession } from "@/lib/auth/session";

/**
 * Oturumsuz hiçbir istek panel içeriğine ulaşmaz (Spec 0004, AC-1). Oturum girişten itibaren mutlak 8
 * saattir; yenileme yoktur (R-10). Süresi dolan kullanıcı giriş ekranına, girişten sonra da aynı adrese
 * döner (AC-2, AC-10).
 */
export async function middleware(request: NextRequest) {
  const seal = request.cookies.get(SESSION_COOKIE)?.value;
  const session = await unsealSession(seal).catch(() => null);
  const now = Math.floor(Date.now() / 1000);

  if (session && session.expiresAt > now) {
    return withNoStore(NextResponse.next());
  }

  const login = new URL("/giris", request.url);
  login.searchParams.set("returnTo", request.nextUrl.pathname + request.nextUrl.search);
  if (seal) {
    login.searchParams.set("neden", "sure");
  }
  const response = isFetchAction(request) ? actionRedirect(login) : NextResponse.redirect(login);
  response.cookies.delete(SESSION_COOKIE);
  return response;
}

/**
 * Sayfadan çağrılan server action (`next-action` başlıklı fetch POST). Böyle bir isteğe HTTP yönlendirmesi
 * dönülemez: fetch 307'yi POST olarak izler, giriş ekranının yanıtını action sonucu olarak çözemez ve ekran hata
 * sınırına düşer (bug G-2).
 */
function isFetchAction(request: NextRequest): boolean {
  return request.method === "POST" && request.headers.has("next-action");
}

/**
 * Server action yönlendirmesi, Next'in kendi action yönlendirmesiyle aynı biçimde: 200 ve `x-action-redirect`
 * başlığı; istemci yönlendirmeyi kendisi yapar (next/dist/server/app-render/action-handler.js). Bu biçim Next'in iç
 * sözleşmesidir; sürüm yükseltmesinde bozulursa G-2 e2e testi kırmızı olur.
 */
function actionRedirect(login: URL): NextResponse {
  return new NextResponse(null, { status: 200, headers: { "x-action-redirect": `${login.pathname}${login.search};replace` } });
}

// Log içeriği taşıyan yanıtlar tarayıcı önbelleğine yazılmaz: çıkıştan sonra geri tuşu içerik göstermez.
function withNoStore(response: NextResponse) {
  response.headers.set("Cache-Control", "no-store");
  return response;
}

export const config = {
  // Giriş ekranı, çıkış, statik dosyalar ve yalnızca tam `/health` adresi (Spec 0008, R-3) oturum istemez.
  matcher: ["/((?!giris|auth/|_next/static|_next/image|favicon.ico|health$).*)"],
};
