// Consola de administración de πDF.
// Todo lo que se puede hacer aquí lo decide Supabase con RLS: public.is_admin().

(function () {
  'use strict';

  var barra = document.getElementById('barra');
  if (barra) {
    var pintar = function () { barra.classList.toggle('pegada', window.scrollY > 8); };
    pintar();
    window.addEventListener('scroll', pintar, { passive: true });
  }

  var aviso = document.getElementById('aviso-admin');
  if (!window.supabase || !window.PIDF_SUPABASE_URL) {
    aviso.textContent = 'No se pudo cargar la librería de Supabase.';
    return;
  }

  var cliente = window.supabase.createClient(window.PIDF_SUPABASE_URL, window.PIDF_SUPABASE_KEY);

  var esc = function (v) {
    return String(v === null || v === undefined ? '' : v)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
  };
  var fecha = function (v) {
    return v ? new Date(v).toLocaleString('es-ES', { dateStyle: 'short', timeStyle: 'short' }) : '—';
  };
  var dia = function (v) {
    return v ? new Date(v).toLocaleDateString('es-ES') : '—';
  };
  var dolares = function (centimos) {
    return ((Number(centimos) || 0) / 100).toLocaleString('en-US', { style: 'currency', currency: 'USD' });
  };
  var chipEstado = function (estado) {
    var mapa = {
      paid: ['ok', 'Pagado'], pending: ['alerta', 'Pendiente'], refunded: ['', 'Devuelto'], cancelled: ['mal', 'Cancelado'],
      requested: ['alerta', 'Solicitada'], approved: ['alerta', 'Aprobada'], rejected: ['mal', 'Rechazada'], done: ['ok', 'Hecha'],
      open: ['alerta', 'Abierto'], answered: ['ok', 'Respondido'], closed: ['', 'Cerrado'],
      pro: ['ok', 'Pro'], free: ['', 'Gratis'], active: ['ok', 'Activa']
    };
    var par = mapa[estado] || ['', estado];
    return '<span class="chip ' + par[0] + '">' + esc(par[1]) + '</span>';
  };
  var vacio = function (columnas, texto) {
    return '<tr><td colspan="' + columnas + '" class="vacio">' + esc(texto) + '</td></tr>';
  };
  var decir = function (texto, error) {
    aviso.textContent = texto;
    aviso.style.color = error ? '#f87171' : 'var(--verde)';
    if (!error) window.setTimeout(function () { aviso.textContent = ''; }, 4000);
  };

  // ---------------------------------------------------------------- sesión y permisos

  var esAdmin = false;
  var cargados = {};

  async function iniciar() {
    var sesion = (await cliente.auth.getSession()).data.session;
    if (!sesion) {
      location.href = 'index.html#cuenta';
      return;
    }

    document.getElementById('admin-email').textContent = sesion.user.email;

    var permiso = await cliente.rpc('is_admin');
    esAdmin = !permiso.error && permiso.data === true;

    if (!esAdmin) {
      aviso.textContent = 'Esta cuenta no tiene permiso de administración. Entra con la cuenta del dueño.';
      aviso.style.color = '#f87171';
      return;
    }

    document.getElementById('zona-admin').hidden = false;
    await cargar('resumen');
  }

  // ---------------------------------------------------------------- pestañas

  document.querySelectorAll('.pestana').forEach(function (boton) {
    boton.addEventListener('click', function () {
      document.querySelectorAll('.pestana').forEach(function (b) { b.classList.remove('activa'); });
      document.querySelectorAll('.panel-admin').forEach(function (p) { p.classList.remove('activo'); });
      boton.classList.add('activa');
      document.getElementById('panel-' + boton.dataset.panel).classList.add('activo');
      cargar(boton.dataset.panel, true);
    });
  });

  async function cargar(nombre, forzar) {
    if (!esAdmin) return;
    if (cargados[nombre] && !forzar) return;
    cargados[nombre] = true;
    if (nombre === 'resumen') await cargarResumen();
    if (nombre === 'usuarios') await cargarUsuarios();
    if (nombre === 'pedidos') await cargarPedidos();
    if (nombre === 'devoluciones') await cargarDevoluciones();
    if (nombre === 'soporte') await cargarTickets();
    if (nombre === 'versiones') await cargarVersiones();
    if (nombre === 'auditoria') await cargarAuditoria();
  }

  // ---------------------------------------------------------------- resumen

  async function cargarResumen() {
    var caja = document.getElementById('metricas');
    var datos = await cliente.rpc('admin_overview');

    if (datos.error) {
      caja.innerHTML = '<p class="vacio">' + esc(datos.error.message) + '</p>';
      return;
    }

    var d = datos.data || {};
    var tarjetas = [
      ['Usuarios', d.usuarios, ''],
      ['Con licencia', d.pro, 'destacada'],
      ['Ingresos', dolares(d.ingresos_centimos), ''],
      ['Tickets abiertos', d.tickets_abiertos, ''],
      ['Pedidos pendientes', d.pedidos_pendientes, ''],
      ['Devoluciones', d.devoluciones_abiertas, ''],
      ['Dispositivos', d.dispositivos, ''],
      ['Envíos a la nube', d.envios, '']
    ];

    caja.innerHTML = tarjetas.map(function (t) {
      return '<div class="metrica ' + t[2] + '"><span>' + esc(t[0]) + '</span><strong>' + esc(t[1]) + '</strong></div>';
    }).join('');

    var ultimos = await cliente.from('tickets').select('subject, email, status, created_at')
      .order('created_at', { ascending: false }).limit(6);

    document.getElementById('resumen-tickets').innerHTML = (ultimos.data && ultimos.data.length)
      ? ultimos.data.map(function (t) {
          return '<tr><td>' + esc(t.subject) + '</td><td>' + esc(t.email) + '</td><td>' + chipEstado(t.status) + '</td><td>' + fecha(t.created_at) + '</td></tr>';
        }).join('')
      : vacio(4, 'Sin tickets.');
  }

  // ---------------------------------------------------------------- usuarios

  async function cargarUsuarios() {
    var cuerpo = document.getElementById('tabla-usuarios');
    var res = await cliente.rpc('admin_users');

    if (res.error) {
      cuerpo.innerHTML = vacio(7, res.error.message);
      return;
    }

    if (!res.data || !res.data.length) {
      cuerpo.innerHTML = vacio(7, 'Todavía no hay usuarios.');
      return;
    }

    cuerpo.innerHTML = res.data.map(function (u) {
      var botones = u.plan === 'pro'
        ? '<button class="boton mini" data-pro="0" data-email="' + esc(u.email) + '">Quitar pro</button>'
        : '<button class="boton mini principal" data-pro="1" data-email="' + esc(u.email) + '">Dar pro</button>';
      return '<tr>' +
        '<td>' + esc(u.email) + '</td>' +
        '<td>' + dia(u.creado) + '</td>' +
        '<td>' + fecha(u.ultimo_acceso) + '</td>' +
        '<td>' + (u.confirmado ? '<span class="chip ok">Sí</span>' : '<span class="chip alerta">No</span>') + '</td>' +
        '<td>' + chipEstado(u.plan) + '</td>' +
        '<td>' + esc(u.dispositivos) + '</td>' +
        '<td><div class="acciones-fila">' + botones + '</div></td>' +
        '</tr>';
    }).join('');

    cuerpo.querySelectorAll('[data-pro]').forEach(function (boton) {
      boton.addEventListener('click', async function () {
        var dar = boton.dataset.pro === '1';
        var correo = boton.dataset.email;
        if (!window.confirm((dar ? '¿Dar licencia pro a ' : '¿Quitar la licencia pro a ') + correo + '?')) return;

        boton.disabled = true;
        var r = await cliente.rpc('admin_set_license', {
          p_email: correo,
          p_plan: dar ? 'pro' : 'free',
          p_status: 'active',
          p_days: null
        });

        decir(r.error ? r.error.message : String(r.data), !!r.error);
        if (!r.error) { cargados.usuarios = false; await cargarUsuarios(); }
        boton.disabled = false;
      });
    });
  }

  // ---------------------------------------------------------------- pedidos

  async function cargarPedidos() {
    var cuerpo = document.getElementById('tabla-pedidos');
    var res = await cliente.from('orders')
      .select('id, email, concept, amount_cents, status, invoice_number, created_at')
      .order('created_at', { ascending: false }).limit(100);

    if (res.error) { cuerpo.innerHTML = vacio(7, res.error.message); return; }

    if (!res.data || !res.data.length) {
      cuerpo.innerHTML = vacio(7, 'Sin pedidos todavía. Crea el primero arriba.');
      return;
    }

    cuerpo.innerHTML = res.data.map(function (p) {
      var acciones = '';
      if (p.status === 'pending') {
        acciones += '<button class="boton mini principal" data-pagar="' + p.id + '" data-email="' + esc(p.email) + '">Marcar pagado</button>';
        acciones += '<button class="boton mini" data-cancelar="' + p.id + '">Cancelar</button>';
      }
      if (p.status === 'paid') {
        acciones += '<button class="boton mini" data-devolver="' + p.id + '" data-email="' + esc(p.email) + '" data-importe="' + p.amount_cents + '">Devolver</button>';
      }
      return '<tr>' +
        '<td>' + esc(p.invoice_number || '—') + '</td>' +
        '<td>' + esc(p.email) + '</td>' +
        '<td>' + esc(p.concept) + '</td>' +
        '<td>' + dolares(p.amount_cents) + '</td>' +
        '<td>' + chipEstado(p.status) + '</td>' +
        '<td>' + dia(p.created_at) + '</td>' +
        '<td><div class="acciones-fila">' + (acciones || '—') + '</div></td>' +
        '</tr>';
    }).join('');

    cuerpo.querySelectorAll('[data-pagar]').forEach(function (b) {
      b.addEventListener('click', async function () {
        b.disabled = true;
        var numero = 'PIDF-' + new Date().getFullYear() + '-' + String(Math.floor(Math.random() * 9000) + 1000);
        var r = await cliente.from('orders').update({
          status: 'paid', invoice_number: numero, invoice_date: new Date().toISOString()
        }).eq('id', b.dataset.pagar);

        if (!r.error) {
          await cliente.rpc('admin_log', { p_action: 'pedido pagado', p_detail: b.dataset.email + ' · ' + numero });
          decir('Pedido marcado como pagado y factura ' + numero + ' creada.');
        } else {
          decir(r.error.message, true);
        }
        cargados.pedidos = false;
        await cargarPedidos();
        cargados.resumen = false;
      });
    });

    cuerpo.querySelectorAll('[data-cancelar]').forEach(function (b) {
      b.addEventListener('click', async function () {
        var r = await cliente.from('orders').update({ status: 'cancelled' }).eq('id', b.dataset.cancelar);
        if (r.error) { decir(r.error.message, true); return; }
        decir('Pedido cancelado.');
        cargados.pedidos = false;
        await cargarPedidos();
      });
    });

    cuerpo.querySelectorAll('[data-devolver]').forEach(function (b) {
      b.addEventListener('click', async function () {
        if (!window.confirm('¿Registrar una devolución de ' + dolares(b.dataset.importe) + ' para ' + b.dataset.email + '?')) return;
        var motivo = window.prompt('Motivo de la devolución:', 'Solicitud del cliente') || 'Solicitud del cliente';
        var r = await cliente.from('refunds').insert({
          order_id: b.dataset.devolver, email: b.dataset.email,
          amount_cents: Number(b.dataset.importe), reason: motivo, status: 'requested'
        });
        if (r.error) { decir(r.error.message, true); return; }
        decir('Devolución registrada. Apruébala en la pestaña Devoluciones.');
        cargados.devoluciones = false;
      });
    });
  }

  // ---------------------------------------------------------------- devoluciones

  async function cargarDevoluciones() {
    var cuerpo = document.getElementById('tabla-devoluciones');
    var res = await cliente.from('refunds')
      .select('id, email, amount_cents, reason, status, created_at')
      .order('created_at', { ascending: false }).limit(100);

    if (res.error) { cuerpo.innerHTML = vacio(6, res.error.message); return; }

    if (!res.data || !res.data.length) {
      cuerpo.innerHTML = vacio(6, 'Sin devoluciones.');
      return;
    }

    cuerpo.innerHTML = res.data.map(function (d) {
      var acciones = '';
      if (d.status === 'requested') {
        acciones = '<button class="boton mini principal" data-aprobar="' + d.id + '">Aprobar</button>' +
                   '<button class="boton mini" data-rechazar="' + d.id + '">Rechazar</button>';
      } else if (d.status === 'approved') {
        acciones = '<button class="boton mini" data-hecha="' + d.id + '">Marcar devuelta</button>';
      }
      return '<tr><td>' + esc(d.email) + '</td><td>' + dolares(d.amount_cents) + '</td><td>' + esc(d.reason) +
        '</td><td>' + chipEstado(d.status) + '</td><td>' + dia(d.created_at) + '</td>' +
        '<td><div class="acciones-fila">' + (acciones || '—') + '</div></td></tr>';
    }).join('');

    var cambiar = async function (id, estado, texto) {
      var r = await cliente.from('refunds').update({ status: estado, resolved_at: new Date().toISOString() }).eq('id', id);
      if (r.error) { decir(r.error.message, true); return; }
      decir(texto);
      cargados.devoluciones = false;
      await cargarDevoluciones();
    };

    cuerpo.querySelectorAll('[data-aprobar]').forEach(function (b) {
      b.addEventListener('click', function () { cambiar(b.dataset.aprobar, 'approved', 'Devolución aprobada.'); });
    });
    cuerpo.querySelectorAll('[data-rechazar]').forEach(function (b) {
      b.addEventListener('click', function () { cambiar(b.dataset.rechazar, 'rejected', 'Devolución rechazada.'); });
    });
    cuerpo.querySelectorAll('[data-hecha]').forEach(function (b) {
      b.addEventListener('click', function () { cambiar(b.dataset.hecha, 'done', 'Devolución completada.'); });
    });
  }

  // ---------------------------------------------------------------- soporte

  var ticketAbierto = null;

  async function cargarTickets() {
    var cuerpo = document.getElementById('tabla-tickets');
    var res = await cliente.from('tickets')
      .select('id, subject, email, category, priority, status, created_at')
      .order('created_at', { ascending: false }).limit(100);

    if (res.error) { cuerpo.innerHTML = vacio(7, res.error.message); return; }

    if (!res.data || !res.data.length) {
      cuerpo.innerHTML = vacio(7, 'Sin tickets. Los clientes los crean desde su panel.');
      return;
    }

    cuerpo.innerHTML = res.data.map(function (t) {
      return '<tr><td>' + esc(t.subject) + '</td><td>' + esc(t.email) + '</td><td>' + esc(t.category) +
        '</td><td>' + esc(t.priority) + '</td><td>' + chipEstado(t.status) + '</td><td>' + dia(t.created_at) + '</td>' +
        '<td><button class="boton mini" data-ticket="' + t.id + '">Abrir</button></td></tr>';
    }).join('');

    cuerpo.querySelectorAll('[data-ticket]').forEach(function (b) {
      b.addEventListener('click', function () { abrirTicket(b.dataset.ticket); });
    });
  }

  async function abrirTicket(id) {
    ticketAbierto = id;
    var caja = document.getElementById('caja-ticket');
    caja.hidden = false;

    var t = await cliente.from('tickets').select('*').eq('id', id).single();
    if (t.error) { decir(t.error.message, true); return; }

    document.getElementById('ticket-titulo').textContent = t.data.subject;
    document.getElementById('ticket-meta').textContent = t.data.email + ' · ' + t.data.category + ' · ' + fecha(t.data.created_at);

    var mensajes = await cliente.from('ticket_messages')
      .select('author, author_email, body, created_at').eq('ticket_id', id).order('created_at');

    var lista = [{ author: 'user', author_email: t.data.email, body: t.data.body, created_at: t.data.created_at }]
      .concat(mensajes.data || []);

    document.getElementById('ticket-conversacion').innerHTML = lista.map(function (m) {
      return '<div class="mensaje ' + (m.author === 'staff' ? 'staff' : '') + '"><b>' +
        (m.author === 'staff' ? 'Soporte πDF' : esc(m.author_email || 'Cliente')) + ' · ' + fecha(m.created_at) +
        '</b>' + esc(m.body) + '</div>';
    }).join('');

    caja.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }

  document.getElementById('cerrar-caja').addEventListener('click', function () {
    document.getElementById('caja-ticket').hidden = true;
    ticketAbierto = null;
  });

  document.getElementById('form-respuesta').addEventListener('submit', async function (evento) {
    evento.preventDefault();
    if (!ticketAbierto) return;
    var texto = document.getElementById('respuesta').value.trim();
    if (!texto) return;

    var r = await cliente.from('ticket_messages').insert({
      ticket_id: ticketAbierto, author: 'staff', author_email: 'soporte@pidf.app', body: texto
    });
    if (r.error) { decir(r.error.message, true); return; }

    await cliente.from('tickets').update({ status: 'answered', updated_at: new Date().toISOString() }).eq('id', ticketAbierto);
    await cliente.rpc('admin_log', { p_action: 'respuesta a ticket', p_detail: ticketAbierto });

    document.getElementById('respuesta').value = '';
    decir('Respuesta guardada. El cliente la verá en su panel.');
    cargados.soporte = false;
    await cargarTickets();
    await abrirTicket(ticketAbierto);
  });

  document.getElementById('cerrar-ticket').addEventListener('click', async function () {
    if (!ticketAbierto) return;
    await cliente.from('tickets').update({ status: 'closed', updated_at: new Date().toISOString() }).eq('id', ticketAbierto);
    decir('Ticket cerrado.');
    document.getElementById('caja-ticket').hidden = true;
    ticketAbierto = null;
    cargados.soporte = false;
    await cargarTickets();
  });

  // ---------------------------------------------------------------- versiones

  async function cargarVersiones() {
    var cuerpo = document.getElementById('tabla-versiones');
    var res = await cliente.from('releases')
      .select('id, version, channel, published, created_at, notes')
      .order('created_at', { ascending: false }).limit(50);

    if (res.error) { cuerpo.innerHTML = vacio(5, res.error.message); return; }

    if (!res.data || !res.data.length) {
      cuerpo.innerHTML = vacio(5, 'Sin versiones registradas.');
      return;
    }

    cuerpo.innerHTML = res.data.map(function (v) {
      return '<tr><td>' + esc(v.version) + '</td><td>' + esc(v.channel) + '</td>' +
        '<td>' + (v.published ? '<span class="chip ok">Publicada</span>' : '<span class="chip">Borrador</span>') + '</td>' +
        '<td>' + dia(v.created_at) + '</td>' +
        '<td><div class="acciones-fila"><button class="boton mini" data-publicar="' + v.id + '" data-estado="' + (v.published ? '0' : '1') + '">' +
        (v.published ? 'Ocultar' : 'Publicar') + '</button></div></td></tr>';
    }).join('');

    cuerpo.querySelectorAll('[data-publicar]').forEach(function (b) {
      b.addEventListener('click', async function () {
        var r = await cliente.from('releases').update({ published: b.dataset.estado === '1' }).eq('id', b.dataset.publicar);
        if (r.error) { decir(r.error.message, true); return; }
        decir('Versión actualizada.');
        cargados.versiones = false;
        await cargarVersiones();
      });
    });
  }

  async function cargarAuditoria() {
    var cuerpo = document.getElementById('tabla-auditoria');
    var res = await cliente.from('admin_audit')
      .select('created_at, admin_email, action, detail')
      .order('created_at', { ascending: false }).limit(200);

    if (res.error) { cuerpo.innerHTML = vacio(4, res.error.message); return; }

    cuerpo.innerHTML = (res.data && res.data.length)
      ? res.data.map(function (a) {
          return '<tr><td>' + fecha(a.created_at) + '</td><td>' + esc(a.admin_email) + '</td><td>' +
            esc(a.action) + '</td><td>' + esc(a.detail) + '</td></tr>';
        }).join('')
      : vacio(4, 'Sin movimientos.');
  }

  // ---------------------------------------------------------------- formularios fijos

  document.getElementById('form-pedido').addEventListener('submit', async function (evento) {
    evento.preventDefault();
    if (!esAdmin) return;

    var correo = document.getElementById('pedido-email').value.trim();
    if (!correo) return;
    var concepto = document.getElementById('pedido-concepto').value.trim() || 'Licencia de la nube';
    var importe = Math.round(Number(document.getElementById('pedido-importe').value || 0) * 100);
    var estado = document.getElementById('pedido-estado').value;
    var notas = document.getElementById('pedido-notas').value.trim();
    var numero = estado === 'paid'
      ? 'PIDF-' + new Date().getFullYear() + '-' + String(Math.floor(Math.random() * 9000) + 1000)
      : null;

    var r = await cliente.from('orders').insert({
      email: correo, concept: concepto, amount_cents: importe, status: estado, notes: notas,
      invoice_number: numero, invoice_date: estado === 'paid' ? new Date().toISOString() : null
    });

    if (r.error) { decir(r.error.message, true); return; }
    decir(numero ? 'Pedido añadido con la factura ' + numero + '.' : 'Pedido añadido.');
    evento.target.reset();
    document.getElementById('pedido-concepto').value = 'Licencia de la nube';
    document.getElementById('pedido-importe').value = '0';
    cargados.pedidos = false;
    cargados.resumen = false;
    await cargarPedidos();
  });

  document.getElementById('form-version').addEventListener('submit', async function (evento) {
    evento.preventDefault();
    if (!esAdmin) return;

    var version = document.getElementById('version-numero').value.trim();
    if (!version) return;

    var r = await cliente.from('releases').insert({
      version: version,
      channel: document.getElementById('version-canal').value,
      win_x64_url: document.getElementById('version-win').value.trim() || null,
      win_arm64_url: document.getElementById('version-arm').value.trim() || null,
      android_url: document.getElementById('version-apk').value.trim() || null,
      notes: document.getElementById('version-notas').value.trim() || null,
      published: false
    });

    if (r.error) { decir(r.error.message, true); return; }
    decir('Versión guardada como borrador. Publícala cuando los binarios estén subidos.');
    evento.target.reset();
    cargados.versiones = false;
    await cargarVersiones();
  });

  // ---------------------------------------------------------------- salir

  document.getElementById('salir').addEventListener('click', async function () {
    await cliente.auth.signOut();
    location.href = 'index.html';
  });

  iniciar();
})();
