import type { Metadata } from "next";
import { listRoles } from "@/lib/api-client";
import { RolListesi } from "./rol-listesi";

export const metadata: Metadata = { title: "AIHub — Roller" };

/**
 * "Roller" ekranı (Spec 0023, R-4, C-3, AC-10). Yalnızca Süper Admin okur; kural backend'dedir. Süper Admin olmayan
 * kullanıcı adresi elle açarsa 403 gelir ve liste gösterilmez. Okuma arızasında "yeniden dene" (error.tsx).
 */
export default async function RollerPage() {
  const result = await listRoles("/roller");
  if (!result.ok && result.kind === "forbidden") {
    return (
      <>
        <h1 className="mb-4 text-xl font-semibold">Roller</h1>
        <div role="status" className="rounded border border-zinc-300 p-6 dark:border-zinc-700">
          <p className="font-medium">Bu sayfayı görme yetkiniz yok.</p>
        </div>
      </>
    );
  }
  if (!result.ok) {
    throw new Error("Roller okunamadı.");
  }
  return <RolListesi roller={result.data.roles} yetkiler={result.data.permissions} />;
}
