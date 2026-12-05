// Cliente de Supabase para las Edge Functions.
//
// La clave de servicio se salta las reglas de acceso, así que este módulo solo
// se usa en el servidor: nunca en la app ni en el navegador.

import { createClient } from "jsr:@supabase/supabase-js@2";

export const supraUrl = Deno.env.get("SUPABASE_URL")!;
export const serviceKey = Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!;
export const anonKey = Deno.env.get("SUPABASE_ANON_KEY")!;

export function admin() {
    return createClient(supraUrl, serviceKey, {
        auth: { persistSession: false, autoRefreshToken: false },
    });
}

/** Devuelve el usuario que firma la petición, o null. */
export async function userFromRequest(req: Request) {
    const auth = req.headers.get("Authorization") ?? "";
    const token = auth.toLowerCase().startsWith("bearer ") ? auth.slice(7) : "";
    if (!token) return null;

    const client = createClient(supraUrl, anonKey, {
        global: { headers: { Authorization: `Bearer ${token}` } },
        auth: { persistSession: false, autoRefreshToken: false },
    });

    const { data, error } = await client.auth.getUser();
    if (error) return null;
    return data.user;
}

/** La cuenta a la que pertenece el usuario (la primera, la de siempre). */
export async function accountOf(userId: string) {
    const { data } = await admin()
        .from("account_members")
        .select("account_id")
        .eq("user_id", userId)
        .order("created_at", { ascending: true })
        .limit(1)
        .maybeSingle();

    return (data?.account_id as string | undefined) ?? null;
}

const PERMITIDOS = [
    "https://pidf.app",
    "https://www.pidf.app",
    "https://pidf-web.pages.dev",
    "http://localhost:8080",
    "http://127.0.0.1:8080",
];

export function cors(origin: string | null) {
    const allow = origin && PERMITIDOS.includes(origin)
        ? origin
        : "https://pidf.app";

    return {
        "Access-Control-Allow-Origin": allow,
        "Access-Control-Allow-Headers":
            "authorization, x-client-info, apikey, content-type",
        "Access-Control-Allow-Methods": "POST, OPTIONS",
        "Vary": "Origin",
    };
}

export function json(
    body: unknown,
    status = 200,
    origin: string | null = null,
) {
    return new Response(JSON.stringify(body), {
        status,
        headers: { ...cors(origin), "Content-Type": "application/json" },
    });
}
