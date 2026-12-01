-- Shared application workspace. No account UI and no unrestricted table access.
create table private.simulation_workspaces (
    id uuid primary key default gen_random_uuid(),
    name text not null,
    key_hash bytea not null unique,
    enabled boolean not null default true
);
create table private.simulation_queue (
    id uuid primary key,
    workspace_id uuid not null references private.simulation_workspaces(id),
    first_name text not null,
    last_name text not null,
    configuration jsonb not null,
    status text not null default 'bekliyor' check(status in ('bekliyor','oynaniyor','tamamlandi','kesildi')),
    claim_token uuid,
    created_at timestamptz not null default now(),
    started_at timestamptz,
    heartbeat_at timestamptz,
    ended_at timestamptz,
    end_reason text,
    result jsonb,
    unique(workspace_id,claim_token)
);
create index simulation_queue_waiting on private.simulation_queue(workspace_id,created_at,id) where status='bekliyor';
create index simulation_queue_history on private.simulation_queue(workspace_id,created_at desc,id);
alter table private.simulation_workspaces enable row level security;
alter table private.simulation_queue enable row level security;
revoke all on private.simulation_workspaces,private.simulation_queue from public,anon,authenticated;

create function private.bup_queue(p_key text,p_action text,p_payload jsonb default '{}')
returns jsonb language plpgsql security definer set search_path='' as $$
declare
    workspace uuid;
    item private.simulation_queue;
    config jsonb;
    payload_id uuid;
    token uuid;
    output jsonb;
begin
    -- The capability is limited to this workspace, never a Supabase administrative key.
    if p_key is null or length(p_key) < 32 or length(p_key)>128 then raise exception 'Workspace access denied' using errcode='42501'; end if;
    select id into workspace from private.simulation_workspaces where enabled and key_hash=pg_catalog.sha256(pg_catalog.convert_to(p_key,'UTF8'));
    if workspace is null then raise exception 'Workspace access denied' using errcode='42501'; end if;
    if p_payload is null or jsonb_typeof(p_payload)<>'object' then raise exception 'Invalid payload'; end if;
    if p_action in ('list','claim') then
        -- A lost game is never automatically played again by another computer.
        update private.simulation_queue set status='kesildi',end_reason='Oyun bağlantısı kesildi; yerel veriler tekrar açılışta gönderilecek.'
        where workspace_id=workspace and status='oynaniyor' and heartbeat_at < now()-interval '5 minutes';
    end if;
    if p_action='list' then
        select coalesce(jsonb_agg(to_jsonb(q) order by q.created_at desc,q.id),'[]') into output from
        (select id,first_name,last_name,configuration,status,created_at,started_at,ended_at,end_reason,
            coalesce(jsonb_array_length(result->'samples'),0) as sample_count,
            coalesce(jsonb_array_length(result->'events'),0) as event_count
         from private.simulation_queue where workspace_id=workspace order by created_at desc,id
         limit 100 offset greatest(0,least(coalesce((p_payload->>'offset')::integer,0),1000000))) q;
        return output;
    elsif p_action='create' then
        payload_id:=(p_payload->>'id')::uuid;
        config:=p_payload->'configuration';
        if payload_id is null or coalesce(length(trim(p_payload->>'first_name')),0) not between 1 and 80
            or coalesce(length(trim(p_payload->>'last_name')),0) not between 1 and 80
            or jsonb_typeof(config) is distinct from 'object'
            or coalesce(config->>'simulation_type','driver') not in ('driver','pedestrian')
            or coalesce((config->>'same_direction_cars')::integer,-1) not between 0 and 20
            or coalesce((config->>'oncoming_cars')::integer,-1) not between 0 and 20
            or coalesce((config->>'traffic_speed_kmh')::numeric,-1) not between 10 and 50
            or coalesce((config->>'speed_limit_kmh')::numeric,-1) not between 10 and 120 then raise exception 'Invalid simulation settings'; end if;
        if config->>'simulation_type'='pedestrian' then
            if coalesce((config->>'pedestrian_speed_mps')::numeric,-1) not between 0.8 and 2.5
                or coalesce((config->>'fast_vehicle_speed_kmh')::numeric,-1) not between 30 and 70
                or coalesce((config->>'pedestrian_red_seconds')::numeric,-1) not between 4 and 20
                then raise exception 'Invalid pedestrian settings'; end if;
            config:=jsonb_build_object('simulation_type','pedestrian','pedestrian_speed_mps',(config->>'pedestrian_speed_mps')::numeric,
                'fast_vehicle_speed_kmh',(config->>'fast_vehicle_speed_kmh')::numeric,'pedestrian_red_seconds',(config->>'pedestrian_red_seconds')::numeric,
                'same_direction_cars',0,'oncoming_cars',0,'traffic_speed_kmh',30,'speed_limit_kmh',50);
        else
        config:=jsonb_build_object('same_direction_cars',(config->>'same_direction_cars')::integer,
            'oncoming_cars',(config->>'oncoming_cars')::integer,'traffic_speed_kmh',(config->>'traffic_speed_kmh')::numeric,
            'speed_limit_kmh',(config->>'speed_limit_kmh')::numeric);
        end if;
        insert into private.simulation_queue(id,workspace_id,first_name,last_name,configuration)
            values(payload_id,workspace,trim(p_payload->>'first_name'),trim(p_payload->>'last_name'),config) on conflict(id) do nothing;
        select * into item from private.simulation_queue where id=payload_id and workspace_id=workspace;
        if not found or item.first_name<>trim(p_payload->>'first_name') or item.last_name<>trim(p_payload->>'last_name') or item.configuration<>config
            then raise exception 'Simulation id already used'; end if;
        return jsonb_build_object('id',item.id,'status',item.status);
    elsif p_action='claim' then
        if p_payload ? 'supported_scenarios' and jsonb_typeof(p_payload->'supported_scenarios') is distinct from 'array'
            then raise exception 'Invalid supported scenarios'; end if;
        token:=(p_payload->>'claim_token')::uuid;
        if token is null then raise exception 'Claim token required'; end if;
        -- Serialize retries of one token; different games may claim different jobs concurrently.
        perform pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtextextended(workspace::text||token::text,0));
        select * into item from private.simulation_queue where workspace_id=workspace and claim_token=token for update;
        if not found then
            select * into item from private.simulation_queue where workspace_id=workspace and status='bekliyor'
                and coalesce(p_payload->'supported_scenarios','["five_event_city_v1"]'::jsonb) ?
                    (case when configuration->>'simulation_type'='pedestrian' then 'pedestrian_route_v1' else 'five_event_city_v1' end)
                order by created_at,id limit 1 for update skip locked;
            if not found then return '{}'::jsonb; end if;
            update private.simulation_queue set claim_token=token,status='oynaniyor',started_at=now(),heartbeat_at=now()
                where id=item.id returning * into item;
        end if;
        return jsonb_build_object('id',item.id,'status',item.status,'configuration',item.configuration,
            'participant_code','SIM-'||substr(item.id::text,1,8),'scenario_key',
                case when item.configuration->>'simulation_type'='pedestrian' then 'pedestrian_route_v1' else 'five_event_city_v1' end);
    elsif p_action in ('pulse','finish') then
        payload_id:=(p_payload->>'id')::uuid; token:=(p_payload->>'claim_token')::uuid;
        select * into item from private.simulation_queue where id=payload_id and workspace_id=workspace and claim_token=token for update;
        if not found then raise exception 'Claim access denied' using errcode='42501'; end if;
        if p_action='pulse' then
            update private.simulation_queue set heartbeat_at=now() where id=item.id and status='oynaniyor';
            return jsonb_build_object('id',item.id,'status',item.status);
        end if;
        config:=p_payload->'result';
        if item.configuration->>'simulation_type'='pedestrian' and config->>'scenario_code' is distinct from 'pedestrian_route_v1'
            then raise exception 'Pedestrian result scenario mismatch'; end if;
        if jsonb_typeof(config) is distinct from 'object' or config->>'session_id' is distinct from item.id::text
            or coalesce(config->>'status','') not in ('completed','aborted','interrupted')
            or jsonb_typeof(config->'samples') is distinct from 'array' or jsonb_typeof(config->'events') is distinct from 'array'
            or jsonb_typeof(config->'actions') is distinct from 'array' or config->>'schema_version' is distinct from '1'
            or jsonb_array_length(config->'samples')>100000 or jsonb_array_length(config->'events')>100
            or octet_length(config::text)>25000000 then raise exception 'Invalid final observations'; end if;
        if item.result is not null then
            if item.result<>config then raise exception 'Final observations already committed'; end if;
            return jsonb_build_object('id',item.id,'status',item.status);
        end if;
        update private.simulation_queue set result=config,status=case when config->>'status'='completed' then 'tamamlandi' else 'kesildi' end,
            ended_at=now(),heartbeat_at=now(),end_reason=left(config->>'end_reason',1000) where id=item.id returning * into item;
        return jsonb_build_object('id',item.id,'status',item.status);
    elsif p_action='detail' then
        select * into item from private.simulation_queue where id=(p_payload->>'id')::uuid and workspace_id=workspace;
        if not found then raise exception 'Simulation unavailable'; end if;
        return jsonb_build_object('id',item.id,'first_name',item.first_name,'last_name',item.last_name,'status',item.status,
            'configuration',item.configuration,'created_at',item.created_at,'started_at',item.started_at,'ended_at',item.ended_at,
            'end_reason',item.end_reason,'result',item.result);
    end if;
    raise exception 'Unsupported operation';
end $$;
create function public.bup_queue(p_key text,p_action text,p_payload jsonb default '{}')
returns jsonb language sql security invoker set search_path='' as $$ select private.bup_queue(p_key,p_action,p_payload) $$;
revoke all on function private.bup_queue(text,text,jsonb),public.bup_queue(text,text,jsonb) from public,anon,authenticated;
grant usage on schema private to anon,authenticated;
grant execute on function private.bup_queue(text,text,jsonb),public.bup_queue(text,text,jsonb) to anon,authenticated;
