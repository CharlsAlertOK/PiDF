// session-revoke · cerrar la sesión de otros equipos
//
// La app llama aquí cuando el usuario pulsa «cerrar este equipo», «cerrar los
// que se abrieron después» o «cerrar todos menos este». Hace dos cosas:
//
//   1. marca los dispositivos como revocados (así el equipo lo ve en su latido
//      y borra su sesión),
//   2. cierra de verdad las demás sesiones de Supabase (`scope=others`), para que
//      un equipo revocado no pueda renovar el token ni aunque no abra la app.
//
// Cuerpo: { action: "device" | "after" | "others", id?: uuid, key?: string }
// Respuesta: { revoked: n }

import { admin, json, supraUrl, userFromRequest } from "../_shared/supabase.ts";

Deno.serve(async (req) => {
    const origin = req.headers.get("Origin");
    if (req.method === "OPTIONS") {
        return new Response("ok", { headers: json({}, 200, origin).headers });
    }
    if (req.method !== "POST") {
        return json({ error: "Método no permitido" }, 405, origin);
    }

    const user = await userFromRequest(req);
    if (!user) {
        return json({ error: "Entra en tu cuenta primero." }, 401, origin);
    }

    let body: { action?: string; id?: string; key?: string };
    try {
        body = await req.json();
    } catch {
        return json({ error: "Falta la acción." }, 400, origin);
    }

    const db = admin();
    let revoked = 0;

    switch (body.action) {
        case "device": {
            if (!body.id) {
                return json({ error: "Falta el equipo." }, 400, origin);
            }
            const { error } = await db.rpc("revoke_device", { p_id: body.id });
            if (error) return json({ error: error.message }, 400, origin);
            revoked = 1;
            break;
        }

        case "after": {
            if (!body.key) {
                return json(
                    { error: "Falta la clave de este equipo." },
                    400,
                    origin,
                );
            }
            const { data, error } = await db.rpc("revoke_devices_after", {
                p_key: body.key,
            });
            if (error) return json({ error: error.message }, 400, origin);
            revoked = Number(data ?? 0);
            break;
        }

        case "others": {
            if (!body.key) {
                return json(
                    { error: "Falta la clave de este equipo." },
                    400,
                    origin,
                );
            }
            const { data, error } = await db.rpc("revoke_other_devices", {
                p_key: body.key,
            });
            if (error) return json({ error: error.message }, 400, origin);
            revoked = Number(data ?? 0);
            break;
        }

        default:
            return json({ error: "Acción desconocida." }, 400, origin);
    }

    // Cerrar las demás sesiones de verdad (la de este equipo sigue viva).
    const token = (req.headers.get("Authorization") ?? "").replace(
        /^Bearer\s+/i,
        "",
    );
    let sessionsClosed = false;

    if (revoked > 0 && token) {
        const respuesta = await fetch(
            `${supraUrl}/auth/v1/logout?scope=others`,
            {
                method: "POST",
                headers: {
                    Authorization: `Bearer ${token}`,
                    apikey: Deno.env.get("SUPABASE_ANON_KEY")!,
                },
            },
        );
        sessionsClosed = respuesta.ok;
    }

    return json({ revoked, sessionsClosed }, 200, origin);
});
