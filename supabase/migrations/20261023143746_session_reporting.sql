begin;
create index sessions_participant_owner on public.experiment_sessions(participant_id, owner_id);
create index sessions_experiment_owner on public.experiment_sessions(experiment_id, owner_id);
create index sessions_station_owner on public.experiment_sessions(station_id, owner_id);
create index commands_session_station_owner on public.station_commands(session_id, station_id, owner_id);
create index batches_session_owner on public.telemetry_batches(session_id, owner_id);
create index results_session_owner on public.event_results(session_id, owner_id);
drop index public.sessions_participant;
drop index public.sessions_experiment;

create function private.report_station_session(p_session_id uuid, p_claim_token uuid,
    p_status text, p_upload_status text, p_reason text default null)
returns void language plpgsql security definer set search_path = '' as $$
declare v_session public.experiment_sessions;
begin
    if auth.uid() is null or p_claim_token is null or p_status is null or p_upload_status is null
        or p_status not in ('running','completed','failed','interrupted')
        or p_upload_status not in ('pending','syncing','complete') or length(p_reason) > 4000
        then raise exception 'Invalid report'; end if;
    select e.* into v_session from public.experiment_sessions e
        join public.stations s on s.id = e.station_id
        join public.station_commands c on c.session_id = e.id
        where e.id = p_session_id and s.device_user_id = auth.uid() and s.enabled
            and c.claim_token = p_claim_token and c.status in ('claimed','acknowledged','failed')
        for update of e;
    if not found then raise exception 'Session access denied'; end if;
    if v_session.status not in ('preparing','running') and v_session.status <> p_status
        then raise exception 'Invalid session transition'; end if;
    if array_position(array['pending','syncing','complete'], p_upload_status)
        < array_position(array['pending','syncing','complete'], v_session.upload_status)
        then raise exception 'Upload state cannot go backwards'; end if;
    update public.experiment_sessions set status = p_status, upload_status = p_upload_status,
        started_at = case when p_status = 'running' then coalesce(started_at,now()) else started_at end,
        ended_at = case when p_status in ('completed','failed','interrupted') then coalesce(ended_at,now()) else ended_at end,
        end_reason = case when p_status in ('completed','failed','interrupted') then p_reason else end_reason end
        where id = p_session_id;
    update public.station_commands set status = case when p_status = 'failed' then 'failed' else 'acknowledged' end
        where session_id = p_session_id;
end $$;
create function public.report_station_session(p_session_id uuid, p_claim_token uuid,
    p_status text, p_upload_status text, p_reason text default null)
returns void language sql security invoker set search_path = ''
as $$ select private.report_station_session(p_session_id,p_claim_token,p_status,p_upload_status,p_reason) $$;
revoke all on function private.report_station_session(uuid,uuid,text,text,text), public.report_station_session(uuid,uuid,text,text,text) from public, anon;
grant execute on function private.report_station_session(uuid,uuid,text,text,text), public.report_station_session(uuid,uuid,text,text,text) to authenticated;
commit;
