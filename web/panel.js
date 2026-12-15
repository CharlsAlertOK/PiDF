// Panel del usuario: licencia, dispositivos e historial de envíos.

(function () {
  'use strict';

  var T = window.T || function (es) { return es; };
  var LOCALE = window.PiDFlocale || 'es-ES';

  var barra = document.getElementById('barra');
  if (barra) {
    var pintarBarra = function () { barra.classList.toggle('pegada', window.scrollY > 8); };
    pintarBarra();
    window.addEventListener('scroll', pintarBarra, { passive: true });
  }

  if (!window.supabase || !window.PIDF_SUPABASE_URL) return;

  var cliente = window.supabase.createClient(window.PIDF_SUPABASE_URL, window.PIDF_SUPABASE_KEY);
  var aviso = document.getElementById('aviso');
  var texto = function (valor) {
    return valor === null || valor === undefined || valor === '' ? '—' : String(valor);
  };
  var fecha = function (valor) {
    return valor ? new Date(valor).toLocaleString(LOCALE) : '—';
  };

  async function cargar() {
    var sesion = (await cliente.auth.getSession()).data.session;
    if (!sesion) {
      location.href = 'index.html';
      return;
    }

    document.getElementById('quien').textContent = sesion.user.email;

    var clave = localStorage.getItem('pidf_device');
    if (!clave) {
      clave = (crypto.randomUUID ? crypto.randomUUID() : 'web-' + Date.now() + '-' + Math.random().toString(16).slice(2));
      localStorage.setItem('pidf_device', clave);
    }
    window.PIDF_DEVICE_KEY = clave;
    await cliente.rpc('register_device', {
      p_key: clave,
      p_name: T('Navegador', 'Browser'),
      p_platform: navigator.userAgent.indexOf('Mobile') >= 0 ? T('Móvil', 'Mobile') : T('Escritorio', 'Desktop'),
      p_version: 'web'
    });

    var permiso = await cliente.rpc('is_admin');
    if (!permiso.error && permiso.data === true) {
      document.getElementById('enlace-admin').hidden = false;
    }

    var licencia = await cliente.rpc('my_license');
    if (licencia.error) {
      aviso.textContent = T('No se pudo leer la licencia: ', 'Could not read the licence: ') + licencia.error.message;
    } else {
      var fila = Array.isArray(licencia.data) ? licencia.data[0] : licencia.data;
      var esPro = fila && fila.plan === 'pro' && fila.status === 'active';
      var plan = document.getElementById('plan');
      plan.textContent = esPro ? T('Plan con licencia', 'Licensed plan') : T('Plan gratuito', 'Free plan');
      plan.className = 'insignia-plan ' + (esPro ? 'pro' : 'free');
      document.getElementById('detalle').textContent = esPro
        ? (fila.valid_until
          ? T('Activa hasta el ', 'Active until ') + new Date(fila.valid_until).toLocaleDateString(LOCALE)
          : T('Activa sin caducidad', 'Active with no expiry'))
        : T('La nube está desactivada. Actívala cuando quieras imprimir a distancia.', 'The cloud is disabled. Turn it on whenever you want to print remotely.');
      if (esPro) {
        document.getElementById('comprar').textContent = T('Ampliar o renovar la licencia', 'Extend or renew the licence');
        document.getElementById('gestionar').hidden = false;
      }
    }

    var dispositivos = await cliente.rpc('my_devices', { p_key: null });

    if (!dispositivos.error && dispositivos.data && dispositivos.data.length) {
      document.getElementById('dispositivos').innerHTML = dispositivos.data
        .map(function (d) {
          var cerrar = d.revoked
            ? '<span class="vacio">' + T('Cerrada', 'Closed') + '</span>'
            : '<button class="boton pequeno" type="button" data-cerrar="' + d.id + '">' + T('Cerrar', 'Close') + '</button>';
          return '<tr><td>' + texto(d.name) + '</td><td>' + texto(d.platform) + '</td><td>' + fecha(d.last_seen_at) + '</td><td>' + cerrar + '</td></tr>';
        })
        .join('');

      document.getElementById('cerrar-otros').hidden = !dispositivos.data.some(function (d) { return !d.revoked; });
    } else {
      var antiguo = await cliente
        .from('devices')
        .select('name, platform, last_seen_at')
        .order('last_seen_at', { ascending: false })
        .limit(10);

      if (antiguo.data && antiguo.data.length) {
        document.getElementById('dispositivos').innerHTML = antiguo.data
          .map(function (d) {
            return '<tr><td>' + texto(d.name) + '</td><td>' + texto(d.platform) + '</td><td>' + fecha(d.last_seen_at) + '</td><td></td></tr>';
          })
          .join('');
      }
    }

    var trabajos = await cliente
      .from('print_jobs')
      .select('file_name, status, created_at')
      .order('created_at', { ascending: false })
      .limit(10);

    if (trabajos.data && trabajos.data.length) {
      document.getElementById('trabajos').innerHTML = trabajos.data
        .map(function (t) {
          return '<tr><td>' + texto(t.file_name) + '</td><td>' + texto(t.status) + '</td><td>' + fecha(t.created_at) + '</td></tr>';
        })
        .join('');
    }

    await cargarFacturas();
    await cargarTickets(sesion.user.email);
  }

  async function cargarFacturas() {
    var res = await cliente
      .from('orders')
      .select('invoice_number, concept, amount_cents, status, created_at')
      .order('created_at', { ascending: false })
      .limit(20);

    if (!res.data || !res.data.length) return;

    var estados = {
      paid: T('Pagada', 'Paid'),
      pending: T('Pendiente', 'Pending'),
      refunded: T('Devuelta', 'Refunded'),
      cancelled: T('Cancelada', 'Cancelled')
    };
    document.getElementById('facturas').innerHTML = res.data
      .map(function (p) {
        var importe = (Number(p.amount_cents) / 100).toLocaleString('en-US', { style: 'currency', currency: 'USD' });
        return '<tr><td>' + texto(p.invoice_number) + '</td><td>' + texto(p.concept) + '</td><td>' + importe +
          '</td><td>' + (estados[p.status] || texto(p.status)) + '</td></tr>';
      })
      .join('');
  }

  async function cargarTickets(correo) {
    var caja = document.getElementById('mis-tickets');
    var res = await cliente
      .from('tickets')
      .select('id, subject, status, created_at')
      .order('created_at', { ascending: false })
      .limit(20);

    if (!res.data || !res.data.length) {
      caja.innerHTML = '<p class="vacio">' + T('Todavía no has abierto ninguna consulta.', 'You have not opened any enquiry yet.') + '</p>';
      return;
    }

    var ids = res.data.map(function (t) { return t.id; });
    var mensajes = await cliente
      .from('ticket_messages')
      .select('ticket_id, author, body, created_at')
      .in('ticket_id', ids)
      .order('created_at');

    var porTicket = {};
    (mensajes.data || []).forEach(function (m) {
      (porTicket[m.ticket_id] = porTicket[m.ticket_id] || []).push(m);
    });

    var nombres = {
      open: T('Abierto', 'Open'),
      answered: T('Respondido', 'Answered'),
      closed: T('Cerrado', 'Closed')
    };

    caja.innerHTML = res.data
      .map(function (t) {
        var hilo = porTicket[t.id] || [];
        return '<article class="ticket"><header><h3>' + texto(t.subject) + '</h3><span class="chip">' +
          (nombres[t.status] || t.status) + '</span></header><div class="hilo">' +
          hilo.map(function (m) {
            return '<p class="' + (m.author === 'staff' ? 'staff' : '') + '"><b>' +
              (m.author === 'staff' ? T('Soporte πDF', 'πDF Support') : T('Tú', 'You')) + ' · ' + fecha(m.created_at) + '</b>' +
              texto(m.body) + '</p>';
          }).join('') +
          (hilo.length ? '' : '<p>' + T('Sin respuestas todavía.', 'No replies yet.') + '</p>') +
          '</div></article>';
      })
      .join('');
  }

  document.getElementById('form-ticket').addEventListener('submit', async function (evento) {
    evento.preventDefault();
    var avisoTicket = document.getElementById('aviso-ticket');
    var sesion = (await cliente.auth.getSession()).data.session;
    if (!sesion) { location.href = 'index.html'; return; }

    avisoTicket.textContent = T('Enviando…', 'Sending…');
    var resultado = await cliente.from('tickets').insert({
      email: sesion.user.email,
      subject: document.getElementById('ticket-asunto').value.trim(),
      body: document.getElementById('ticket-mensaje').value.trim(),
      category: document.getElementById('ticket-categoria').value
    });

    if (resultado.error) {
      avisoTicket.textContent = T('No se pudo enviar: ', 'Could not send: ') + resultado.error.message;
      return;
    }

    avisoTicket.textContent = T('Consulta enviada. Te responderemos pronto.', 'Enquiry sent. We will reply soon.');
    evento.target.reset();
    await cargarTickets(sesion.user.email);
  });

  // --- compra y dispositivos -------------------------------------------------

  async function llamarFuncion(nombre, cuerpo) {
    var sesion = (await cliente.auth.getSession()).data.session;
    if (!sesion) throw new Error(T('Entra en tu cuenta otra vez.', 'Sign in to your account again.'));

    var respuesta = await fetch(window.PIDF_SUPABASE_URL + '/functions/v1/' + nombre, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        apikey: window.PIDF_SUPABASE_KEY,
        Authorization: 'Bearer ' + sesion.access_token
      },
      body: JSON.stringify(cuerpo || {})
    });

    var datos = await respuesta.json().catch(function () { return {}; });
    if (!respuesta.ok) throw new Error(datos.error || T('No se pudo completar la operación.', 'Could not complete the operation.'));
    return datos;
  }

  var planes = document.getElementById('planes-compra');

  document.getElementById('comprar').addEventListener('click', function () {
    planes.hidden = !planes.hidden;
    aviso.textContent = '';
  });

  planes.addEventListener('click', async function (evento) {
    var boton = evento.target.closest('[data-plan]');
    if (!boton) return;

    boton.disabled = true;
    aviso.textContent = T('Abriendo la página de pago…', 'Opening the payment page…');

    try {
      var datos = await llamarFuncion('checkout', { plan: boton.getAttribute('data-plan'), origin: location.origin });
      location.href = datos.url;
    } catch (e) {
      aviso.textContent = e.message;
      boton.disabled = false;
    }
  });

  document.getElementById('gestionar').addEventListener('click', async function () {
    try {
      var datos = await llamarFuncion('portal', { origin: location.origin });
      location.href = datos.url;
    } catch (e) {
      aviso.textContent = e.message;
    }
  });

  document.getElementById('dispositivos').addEventListener('click', async function (evento) {
    var boton = evento.target.closest('[data-cerrar]');
    if (!boton) return;

    boton.disabled = true;
    try {
      await llamarFuncion('session-revoke', { action: 'device', id: boton.getAttribute('data-cerrar') });
      boton.outerHTML = '<span class="vacio">' + T('Cerrada', 'Closed') + '</span>';
    } catch (e) {
      aviso.textContent = e.message;
      boton.disabled = false;
    }
  });

  document.getElementById('cerrar-otros').addEventListener('click', async function () {
    var boton = this;
    boton.disabled = true;
    try {
      var datos = await llamarFuncion('session-revoke', { action: 'others', key: window.PIDF_DEVICE_KEY || null });
      aviso.textContent = T('Se han cerrado ', 'Signed out of ') + datos.revoked + T(' sesiones.', ' sessions.');
      setTimeout(function () { location.reload(); }, 1200);
    } catch (e) {
      aviso.textContent = e.message;
      boton.disabled = false;
    }
  });

  document.getElementById('clave-form').addEventListener('submit', async function (evento) {
    evento.preventDefault();
    var nueva = document.getElementById('clave-nueva').value;
    var repetida = document.getElementById('clave-repetir').value;
    var avisoClave = document.getElementById('aviso-clave');

    if (nueva.length < 8) {
      avisoClave.textContent = T('La contraseña debe tener 8 caracteres o más.', 'The password must be 8 characters or more.');
      return;
    }

    if (nueva !== repetida) {
      avisoClave.textContent = T('Las dos contraseñas no coinciden.', 'The two passwords do not match.');
      return;
    }

    avisoClave.textContent = T('Guardando…', 'Saving…');
    var resultado = await cliente.auth.updateUser({ password: nueva });
    avisoClave.textContent = resultado.error
      ? T('No se pudo cambiar: ', 'Could not change it: ') + resultado.error.message
      : T('Contraseña cambiada. Ya puedes usarla en la web y en la app.', 'Password changed. You can now use it on the website and in the app.');

    if (!resultado.error) {
      document.getElementById('clave-nueva').value = '';
      document.getElementById('clave-repetir').value = '';
    }
  });

  document.getElementById('salir').addEventListener('click', async function () {
    await cliente.auth.signOut();
    location.href = 'index.html';
  });

  cargar();
})();
