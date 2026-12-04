-- Auditoría completa de los trabajos de impresión.
--
-- Antes solo se registraba el momento en que un equipo tomaba el trabajo. Ahora cada
-- cambio de estado queda en `job_events`, venga de donde venga (Windows, Android, un
-- reintento del servidor o una cancelación desde el móvil). Así el historial cuenta la
-- vida entera del trabajo y sirve para diagnosticar sin tocar la base de datos.

create or replace function public.log_job_status_change()
returns trigger
language plpgsql
security definer
set search_path = public
as $$
declare
  v_detalle text;
begin
  if tg_op = 'INSERT' then
    insert into public.job_events (job_id, status, detail, actor)
    values (new.id, new.status, 'Trabajo encolado', new.created_by);
    return new;
  end if;

  if new.status is distinct from old.status then
    v_detalle := 'Estado: ' || old.status::text || ' → ' || new.status::text;

    -- Si el cambio viene de un intento fallido, se guarda el motivo.
    if new.attempts > old.attempts and new.last_error is not null then
      v_detalle := v_detalle || ' · ' || left(new.last_error, 300);
    end if;

    insert into public.job_events (job_id, status, detail, actor)
    values (new.id, new.status, v_detalle, auth.uid());
  end if;

  return new;
end;
$$;

drop trigger if exists print_jobs_audit on public.print_jobs;

create trigger print_jobs_audit
after insert or update of status on public.print_jobs
for each row execute function public.log_job_status_change();

-- La función es interna: ni los clientes anónimos ni los autenticados la llaman.
revoke all on function public.log_job_status_change() from public;
revoke all on function public.log_job_status_change() from anon;
revoke all on function public.log_job_status_change() from authenticated;

-- `claim_print_job` ya no apunta el evento a mano: lo hace el disparador, que además
-- conoce el estado anterior. Se redefine sin ese insert para no duplicar líneas.
create or replace function public.claim_print_job(p_device_id uuid)
returns setof public.print_jobs
language plpgsql
security definer
set search_path = public
as $$
declare
  v_job     public.print_jobs;
  v_account uuid;
begin
  if auth.uid() is null then
    raise exception 'Hace falta iniciar sesión';
  end if;

  -- El dispositivo debe ser del usuario, y solo se pueden reclamar trabajos de SU
  -- cuenta. Sin esta comprobación, la función (que se salta RLS) podría tomar
  -- documentos de otras cuentas.
  select d.account_id into v_account
  from public.devices d
  where d.id = p_device_id
    and d.user_id = auth.uid();

  if v_account is null then
    raise exception 'Ese dispositivo no es tuyo';
  end if;

  -- Arriendos abandonados: vuelven a estar disponibles.
  update public.print_jobs j
  set status = 'pending',
      claimed_at = null,
      next_attempt_at = now()
  where j.account_id = v_account
    and j.status in ('claimed', 'printing')
    and j.claimed_at is not null
    and j.claimed_at < now() - interval '10 minutes';

  select * into v_job
  from public.print_jobs j
  where j.account_id = v_account
    and j.status = 'pending'
    and (j.device_id is null or j.device_id = p_device_id)
    and (j.next_attempt_at is null or j.next_attempt_at <= now())
  order by j.created_at
  limit 1
  for update skip locked;

  if v_job.id is null then
    return;
  end if;

  update public.print_jobs
  set status = 'claimed',
      claimed_at = now(),
      device_id = p_device_id
  where id = v_job.id;

  return query
  select * from public.print_jobs where id = v_job.id;
end;
$$;

revoke all on function public.claim_print_job(uuid) from anon;
grant execute on function public.claim_print_job(uuid) to authenticated;
