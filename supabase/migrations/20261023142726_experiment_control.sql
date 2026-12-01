-- Operator/remote station foundation. No accounts, participant data or commands are seeded.
begin;

create table public.participants (
    id uuid primary key default gen_random_uuid(),
    owner_id uuid not null default auth.uid() references auth.users(id),
    code text not null check (length(trim(code)) between 1 and 64),
    display_name text check (length(display_name) <= 160),
    birth_year integer check (birth_year between 1900 and 2100),
    notes text check (length(notes) <= 4000),
    created_at timestamptz not null default now(),
    unique(owner_id, code), unique(id, owner_id)
);

create table public.experiments (
    id uuid primary key default gen_random_uuid(),
    owner_id uuid not null default auth.uid() references auth.users(id),
    name text not null check (length(trim(name)) between 1 and 160),
    scenario_key text not null default 'five_event_city_v1' check (length(scenario_key) between 1 and 100),
    configuration jsonb not null default '{"same_direction_cars":12,"oncoming_cars":8,"traffic_speed_kmh":30,"speed_limit_kmh":50}',
    created_at timestamptz not null default now(),
    check (jsonb_typeof(configuration) = 'object' and octet_length(configuration::text) < 65536),
    unique(id, owner_id)
);

create table public.stations (
    id uuid primary key default gen_random_uuid(),
    owner_id uuid not null default auth.uid() references auth.users(id),
    name text not null check (length(trim(name)) between 1 and 120),
    device_user_id uuid unique references auth.users(id),
    enabled boolean not null default true,
    last_seen_at timestamptz,
    build_version text,
    supported_scenarios text[] not null default '{}',
    created_at timestamptz not null default now(),
    unique(id, owner_id),
    check (device_user_id is null or device_user_id <> owner_id)
);

create table public.experiment_sessions (
    id uuid primary key default gen_random_uuid(),
    owner_id uuid not null default auth.uid() references auth.users(id),
    participant_id uuid not null,
    experiment_id uuid not null,
    station_id uuid not null,
    -- Snapshot: editing an experiment must not rewrite the settings of an existing run.
    participant_code text not null,
    scenario_key text not null,
    configuration jsonb not null,
    status text not null default 'queued' check (status in ('queued','preparing','running','completed','failed','cancelled','interrupted')),
    upload_status text not null default 'pending' check (upload_status in ('pending','syncing','complete')),
    created_at timestamptz not null default now(),
    started_at timestamptz,
    ended_at timestamptz,
    end_reason text,
    foreign key (participant_id, owner_id) references public.participants(id, owner_id),
    foreign key (experiment_id, owner_id) references public.experiments(id, owner_id),
    foreign key (station_id, owner_id) references public.stations(id, owner_id),
    unique(id, owner_id), unique(id, station_id, owner_id),
    check (jsonb_typeof(configuration) = 'object' and octet_length(configuration::text) < 65536)
);
create unique index one_active_session_per_station on public.experiment_sessions(station_id)
    where status in ('queued','preparing','running');

create table public.station_commands (
    id uuid primary key default gen_random_uuid(),
    owner_id uuid not null default auth.uid() references auth.users(id),
    session_id uuid not null,
    station_id uuid not null,
    kind text not null default 'launch' check (kind = 'launch'),
    status text not null default 'queued' check (status in ('queued','claimed','acknowledged','failed','expired','cancelled')),
    created_at timestamptz not null default now(),
    expires_at timestamptz not null default now() + interval '2 minutes',
    claimed_at timestamptz,
    claim_token uuid,
    error_message text,
    foreign key (session_id, station_id, owner_id) references public.experiment_sessions(id, station_id, owner_id),
    unique(session_id, kind),
    check (expires_at > created_at)
);

create table public.telemetry_batches (
    session_id uuid not null,
    owner_id uuid not null,
    sequence integer not null check (sequence >= 0),
    samples jsonb not null,
    received_at timestamptz not null default now(),
    primary key(session_id, sequence),
    foreign key (session_id, owner_id) references public.experiment_sessions(id, owner_id),
    check (jsonb_typeof(samples) = 'array' and jsonb_array_length(samples) between 1 and 1000
        and octet_length(samples::text) < 2000000)
);

create table public.event_results (
    session_id uuid not null,
    owner_id uuid not null,
    sequence integer not null check (sequence >= 0),
    scenario_id integer not null,
    result jsonb not null,
    received_at timestamptz not null default now(),
    primary key(session_id, sequence),
    foreign key (session_id, owner_id) references public.experiment_sessions(id, owner_id),
    check (jsonb_typeof(result) = 'object' and octet_length(result::text) < 65536)
);

create index participants_owner on public.participants(owner_id);
create index experiments_owner on public.experiments(owner_id);
create index stations_owner on public.stations(owner_id);
create index sessions_owner_created on public.experiment_sessions(owner_id, created_at desc);
create index sessions_station on public.experiment_sessions(station_id, status);
create index sessions_participant on public.experiment_sessions(participant_id);
create index sessions_experiment on public.experiment_sessions(experiment_id);
create index commands_station_status on public.station_commands(station_id, status, created_at);
create index commands_owner on public.station_commands(owner_id);
create index batches_owner on public.telemetry_batches(owner_id);
create index results_owner on public.event_results(owner_id);

alter table public.participants enable row level security;
alter table public.experiments enable row level security;
alter table public.stations enable row level security;
alter table public.experiment_sessions enable row level security;
alter table public.station_commands enable row level security;
alter table public.telemetry_batches enable row level security;
alter table public.event_results enable row level security;

revoke all on public.participants, public.experiments, public.stations, public.experiment_sessions,
    public.station_commands, public.telemetry_batches, public.event_results from anon, authenticated;
grant select, insert, update on public.participants, public.experiments, public.stations to authenticated;
grant select on public.experiment_sessions, public.station_commands to authenticated;
grant select, insert on public.telemetry_batches, public.event_results to authenticated;

-- Participants' personal details are never exposed to a station account.
create policy participants_read on public.participants for select to authenticated using (owner_id = (select auth.uid()));
create policy participants_insert on public.participants for insert to authenticated with check (owner_id = (select auth.uid()));
create policy participants_update on public.participants for update to authenticated using (owner_id = (select auth.uid())) with check (owner_id = (select auth.uid()));
create policy experiments_read on public.experiments for select to authenticated using (owner_id = (select auth.uid()));
create policy experiments_insert on public.experiments for insert to authenticated with check (owner_id = (select auth.uid()));
create policy experiments_update on public.experiments for update to authenticated using (owner_id = (select auth.uid())) with check (owner_id = (select auth.uid()));
create policy stations_read on public.stations for select to authenticated
    using (owner_id = (select auth.uid()) or (device_user_id = (select auth.uid()) and enabled));
create policy stations_insert on public.stations for insert to authenticated with check (owner_id = (select auth.uid()));
create policy stations_update on public.stations for update to authenticated using (owner_id = (select auth.uid())) with check (owner_id = (select auth.uid()));
create policy sessions_read on public.experiment_sessions for select to authenticated using (
    owner_id = (select auth.uid()) or exists (
        select 1 from public.stations s where s.id = station_id and s.device_user_id = (select auth.uid()) and s.enabled));
create policy commands_read on public.station_commands for select to authenticated using (
    owner_id = (select auth.uid()) or exists (
        select 1 from public.stations s where s.id = station_id and s.device_user_id = (select auth.uid()) and s.enabled));
create policy batches_read on public.telemetry_batches for select to authenticated
    using (exists (select 1 from public.experiment_sessions e where e.id = session_id));
create policy batches_insert on public.telemetry_batches for insert to authenticated
    with check (exists (select 1 from public.experiment_sessions e where e.id = session_id and e.owner_id = telemetry_batches.owner_id
        and e.status in ('preparing','running','completed','interrupted','failed')));
create policy results_read on public.event_results for select to authenticated
    using (exists (select 1 from public.experiment_sessions e where e.id = session_id));
create policy results_insert on public.event_results for insert to authenticated
    with check (exists (select 1 from public.experiment_sessions e where e.id = session_id and e.owner_id = event_results.owner_id
        and e.status in ('preparing','running','completed','interrupted','failed')));

-- Privileged implementations are not in the exposed public API schema.
create schema if not exists private;
revoke all on schema private from public, anon;
grant usage on schema private to authenticated;

create function private.enqueue_experiment(p_session_id uuid, p_participant_id uuid, p_experiment_id uuid, p_station_id uuid)
returns uuid language plpgsql security definer set search_path = '' as $$
declare v_user uuid := auth.uid(); v_station public.stations; v_participant public.participants; v_experiment public.experiments;
begin
    if v_user is null then raise exception 'Authentication required'; end if;
    -- Retries return the same session; reusing the id for different inputs is an error.
    if exists(select 1 from public.experiment_sessions where id = p_session_id and owner_id = v_user
        and participant_id = p_participant_id and experiment_id = p_experiment_id and station_id = p_station_id) then return p_session_id; end if;
    select * into v_station from public.stations where id = p_station_id and owner_id = v_user for update;
    if not found or not v_station.enabled or v_station.device_user_id is null
        or v_station.last_seen_at is null or v_station.last_seen_at < now() - interval '30 seconds'
        then raise exception 'Station unavailable or not paired'; end if;
    select * into v_participant from public.participants where id = p_participant_id and owner_id = v_user;
    if not found then raise exception 'Participant unavailable'; end if;
    select * into v_experiment from public.experiments where id = p_experiment_id and owner_id = v_user;
    if not found then raise exception 'Experiment unavailable'; end if;
    if not (v_experiment.scenario_key = any(v_station.supported_scenarios)) then raise exception 'Scenario not installed on station'; end if;
    -- A queued command that expired while offline must not block the station forever.
    update public.experiment_sessions e set status = 'cancelled', ended_at = now(), end_reason = 'Launch command expired'
        where e.station_id = p_station_id and e.status = 'queued'
        and exists(select 1 from public.station_commands c where c.session_id = e.id and c.status = 'queued' and c.expires_at <= now());
    update public.station_commands set status = 'expired' where station_id = p_station_id and status = 'queued' and expires_at <= now();
    insert into public.experiment_sessions(id, owner_id, participant_id, experiment_id, station_id, participant_code, scenario_key, configuration)
        values(p_session_id, v_user, p_participant_id, p_experiment_id, p_station_id, v_participant.code, v_experiment.scenario_key, v_experiment.configuration);
    insert into public.station_commands(owner_id, session_id, station_id) values(v_user, p_session_id, p_station_id);
    return p_session_id;
end $$;

create function private.station_heartbeat(p_station_id uuid, p_build_version text, p_scenarios text[])
returns void language plpgsql security definer set search_path = '' as $$
begin
    if auth.uid() is null or length(p_build_version) > 120 or cardinality(p_scenarios) > 100 then raise exception 'Invalid heartbeat'; end if;
    update public.stations set last_seen_at = now(), build_version = p_build_version, supported_scenarios = p_scenarios
        where id = p_station_id and device_user_id = auth.uid() and enabled;
    if not found then raise exception 'Station access denied'; end if;
end $$;

create function private.claim_station_command(p_station_id uuid, p_claim_token uuid)
returns setof public.station_commands language plpgsql security definer set search_path = '' as $$
declare v_command public.station_commands;
begin
    if auth.uid() is null or p_claim_token is null or not exists(select 1 from public.stations where id = p_station_id and device_user_id = auth.uid() and enabled)
        then raise exception 'Station access denied'; end if;
    select * into v_command from public.station_commands where station_id = p_station_id and expires_at > now()
        and (status = 'queued' or (status = 'claimed' and claim_token = p_claim_token))
        order by created_at limit 1 for update skip locked;
    if not found then return; end if;
    update public.station_commands set status = 'claimed', claim_token = p_claim_token, claimed_at = coalesce(claimed_at, now())
        where id = v_command.id returning * into v_command;
    update public.experiment_sessions set status = 'preparing' where id = v_command.session_id and status = 'queued';
    return next v_command;
end $$;

create function public.enqueue_experiment(p_session_id uuid, p_participant_id uuid, p_experiment_id uuid, p_station_id uuid)
returns uuid language sql security invoker set search_path = ''
as $$ select private.enqueue_experiment(p_session_id, p_participant_id, p_experiment_id, p_station_id) $$;
create function public.station_heartbeat(p_station_id uuid, p_build_version text, p_scenarios text[])
returns void language sql security invoker set search_path = ''
as $$ select private.station_heartbeat(p_station_id, p_build_version, p_scenarios) $$;
create function public.claim_station_command(p_station_id uuid, p_claim_token uuid)
returns setof public.station_commands language sql security invoker set search_path = ''
as $$ select * from private.claim_station_command(p_station_id, p_claim_token) $$;

revoke all on function private.enqueue_experiment(uuid,uuid,uuid,uuid), public.enqueue_experiment(uuid,uuid,uuid,uuid),
    private.station_heartbeat(uuid,text,text[]), public.station_heartbeat(uuid,text,text[]),
    private.claim_station_command(uuid,uuid), public.claim_station_command(uuid,uuid) from public, anon;
grant execute on function private.enqueue_experiment(uuid,uuid,uuid,uuid), public.enqueue_experiment(uuid,uuid,uuid,uuid),
    private.station_heartbeat(uuid,text,text[]), public.station_heartbeat(uuid,text,text[]),
    private.claim_station_command(uuid,uuid), public.claim_station_command(uuid,uuid) to authenticated;

commit;
