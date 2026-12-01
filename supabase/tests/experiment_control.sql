-- Integration test. Synthetic users/data exist ONLY within this rolled-back transaction.
begin;
insert into auth.users(id, aud, role, email) values
('f0000000-0000-4000-8000-000000000001','authenticated','authenticated','bup-operator-test@example.invalid'),
('f0000000-0000-4000-8000-000000000002','authenticated','authenticated','bup-other-test@example.invalid'),
('f0000000-0000-4000-8000-000000000003','authenticated','authenticated','bup-device-test@example.invalid');

select set_config('request.jwt.claims','{"sub":"f0000000-0000-4000-8000-000000000001","role":"authenticated"}',true);
set local role authenticated;
insert into public.participants(id,code,display_name) values('f1000000-0000-4000-8000-000000000001','TEST_ONLY','Synthetic participant');
insert into public.experiments(id,name,configuration) values('f2000000-0000-4000-8000-000000000001','TEST_ONLY',
'{"participant_id":"f1000000-0000-4000-8000-000000000001","same_direction_cars":12,"oncoming_cars":8,"traffic_speed_kmh":30,"speed_limit_kmh":50}')
on conflict(id) do update set name=excluded.name, configuration=excluded.configuration;
-- Same ids are safe to retry after a lost save acknowledgement.
insert into public.experiments(id,name,configuration) values('f2000000-0000-4000-8000-000000000001','TEST_ONLY',
'{"participant_id":"f1000000-0000-4000-8000-000000000001","same_direction_cars":12,"oncoming_cars":8,"traffic_speed_kmh":30,"speed_limit_kmh":50}')
on conflict(id) do update set name=excluded.name, configuration=excluded.configuration;
insert into public.stations(id,name,device_user_id) values('f3000000-0000-4000-8000-000000000001','TEST_ONLY','f0000000-0000-4000-8000-000000000003');
do $$ begin
    begin
        perform public.enqueue_experiment('f4000000-0000-4000-8000-000000000001','f1000000-0000-4000-8000-000000000001','f2000000-0000-4000-8000-000000000001','f3000000-0000-4000-8000-000000000001');
        raise exception 'FAILED: offline station accepted';
    exception when raise_exception then
        if sqlerrm not like 'Station unavailable%' then raise; end if;
    end;
end $$;

reset role;
select set_config('request.jwt.claims','{"sub":"f0000000-0000-4000-8000-000000000002","role":"authenticated"}',true);
set local role authenticated;
do $$ begin
    if exists(select 1 from public.participants) or exists(select 1 from public.experiments) or exists(select 1 from public.stations)
        then raise exception 'FAILED: other operator can read owner data'; end if;
end $$;

reset role;
select set_config('request.jwt.claims','{"sub":"f0000000-0000-4000-8000-000000000003","role":"authenticated"}',true);
set local role authenticated;
do $$ begin
    if exists(select 1 from public.participants) then raise exception 'FAILED: station sees participant details'; end if;
end $$;
select public.station_heartbeat('f3000000-0000-4000-8000-000000000001','test-build',array['five_event_city_v1']);

reset role;
select set_config('request.jwt.claims','{"sub":"f0000000-0000-4000-8000-000000000001","role":"authenticated"}',true);
set local role authenticated;
select public.enqueue_experiment('f4000000-0000-4000-8000-000000000001','f1000000-0000-4000-8000-000000000001','f2000000-0000-4000-8000-000000000001','f3000000-0000-4000-8000-000000000001');
select public.enqueue_experiment('f4000000-0000-4000-8000-000000000001','f1000000-0000-4000-8000-000000000001','f2000000-0000-4000-8000-000000000001','f3000000-0000-4000-8000-000000000001');
update public.experiments set configuration = '{"same_direction_cars":16}' where id = 'f2000000-0000-4000-8000-000000000001';
do $$ begin
    if (select configuration ->> 'participant_id' from public.experiment_sessions where id = 'f4000000-0000-4000-8000-000000000001') <> 'f1000000-0000-4000-8000-000000000001' then raise exception 'FAILED: simulation participant link lost'; end if;
    if (select count(*) from public.station_commands) <> 1 then raise exception 'FAILED: duplicate launch command'; end if;
    if (select configuration ->> 'same_direction_cars' from public.experiment_sessions where id = 'f4000000-0000-4000-8000-000000000001') <> '12'
        then raise exception 'FAILED: session snapshot was mutated'; end if;
    begin
        perform public.enqueue_experiment('f4000000-0000-4000-8000-000000000002','f1000000-0000-4000-8000-000000000001','f2000000-0000-4000-8000-000000000001','f3000000-0000-4000-8000-000000000001');
        raise exception 'FAILED: two active sessions accepted';
    exception when unique_violation then null; end;
end $$;

reset role;
select set_config('request.jwt.claims','{"sub":"f0000000-0000-4000-8000-000000000002","role":"authenticated"}',true);
set local role authenticated;
do $$ begin
    if exists(select 1 from public.experiment_sessions) or exists(select 1 from public.station_commands)
        then raise exception 'FAILED: other operator sees session or command'; end if;
end $$;

reset role;
select set_config('request.jwt.claims','{"sub":"f0000000-0000-4000-8000-000000000003","role":"authenticated"}',true);
set local role authenticated;
do $$ declare n integer; begin
    select count(*) into n from public.claim_station_command('f3000000-0000-4000-8000-000000000001','f5000000-0000-4000-8000-000000000001');
    if n <> 1 then raise exception 'FAILED: station cannot claim its command'; end if;
    select count(*) into n from public.claim_station_command('f3000000-0000-4000-8000-000000000001','f5000000-0000-4000-8000-000000000001');
    if n <> 1 then raise exception 'FAILED: command claim retry not idempotent'; end if;
    select count(*) into n from public.claim_station_command('f3000000-0000-4000-8000-000000000001','f5000000-0000-4000-8000-000000000002');
    if n <> 0 then raise exception 'FAILED: second agent claimed command'; end if;
    if (select status from public.experiment_sessions where id = 'f4000000-0000-4000-8000-000000000001') <> 'preparing'
        then raise exception 'FAILED: session not preparing'; end if;
end $$;
insert into public.telemetry_batches(session_id,owner_id,sequence,samples)
    values('f4000000-0000-4000-8000-000000000001','f0000000-0000-4000-8000-000000000001',0,'[{"time_s":0,"speed_kmh":0}]');
select public.report_station_session('f4000000-0000-4000-8000-000000000001','f5000000-0000-4000-8000-000000000001','running','syncing');
select public.report_station_session('f4000000-0000-4000-8000-000000000001','f5000000-0000-4000-8000-000000000001','completed','complete','Test completed');
do $$ begin
    if (select started_at is null or ended_at is null or status <> 'completed' or upload_status <> 'complete'
        from public.experiment_sessions where id = 'f4000000-0000-4000-8000-000000000001')
        then raise exception 'FAILED: report lifecycle'; end if;
    begin
        perform public.report_station_session('f4000000-0000-4000-8000-000000000001','f5000000-0000-4000-8000-000000000001','running','complete');
        raise exception 'FAILED: completed session restarted';
    exception when raise_exception then
        if sqlerrm <> 'Invalid session transition' then raise; end if;
    end;
    begin
        perform public.report_station_session('f4000000-0000-4000-8000-000000000001','f5000000-0000-4000-8000-000000000002','completed','complete');
        raise exception 'FAILED: wrong claim token accepted';
    exception when raise_exception then
        if sqlerrm <> 'Session access denied' then raise; end if;
    end;
end $$;

reset role;
select set_config('request.jwt.claims','{"sub":"f0000000-0000-4000-8000-000000000002","role":"authenticated"}',true);
set local role authenticated;
do $$ begin
    if exists(select 1 from public.telemetry_batches) then raise exception 'FAILED: other operator sees telemetry'; end if;
    begin
        insert into public.telemetry_batches(session_id,owner_id,sequence,samples)
            values('f4000000-0000-4000-8000-000000000001','f0000000-0000-4000-8000-000000000001',1,'[{}]');
        raise exception 'FAILED: other operator inserted telemetry';
    exception when insufficient_privilege then null; end;
end $$;

reset role;
select set_config('request.jwt.claims','{}',true);
set local role anon;
do $$ begin
    begin perform 1 from public.participants; raise exception 'FAILED: anonymous access';
    exception when insufficient_privilege then null; end;
end $$;
reset role;
rollback;
select 'PASS: owner/station isolation, participant privacy, offline rejection, immutable snapshot, single active run, idempotent enqueue and claim, telemetry access, running/completed lifecycle, restart/token denial, anonymous denial; fixtures rolled back.' as result;
