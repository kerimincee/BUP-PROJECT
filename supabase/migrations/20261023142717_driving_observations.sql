-- Apply once in a new Supabase project, using SQL Editor or `supabase db push`.
begin;

create table public.driving_sessions (
    id uuid primary key,
    owner_id uuid not null default auth.uid() references auth.users(id),
    participant_code text not null check (length(participant_code) between 1 and 64),
    started_utc timestamptz not null,
    status text not null check (status in ('completed', 'aborted', 'interrupted')),
    schema_version integer not null check (schema_version = 1),
    data jsonb not null,
    uploaded_at timestamptz not null default now(),
    constraint valid_observation_document check (
        jsonb_typeof(data) = 'object'
        and data ?& array['session_id','participant_code','status','schema_version','samples','events','actions']
        and data ->> 'session_id' = id::text
        and data ->> 'participant_code' = participant_code
        and data ->> 'status' = status
        and (data ->> 'schema_version')::integer = schema_version
        and jsonb_typeof(data -> 'samples') = 'array'
        and jsonb_typeof(data -> 'events') = 'array'
        and jsonb_typeof(data -> 'actions') = 'array'
        and jsonb_array_length(data -> 'samples') <= 100000
        and octet_length(data::text) < 25000000
    )
);

create index driving_sessions_owner_started on public.driving_sessions(owner_id, started_utc desc);
create index driving_sessions_owner_participant on public.driving_sessions(owner_id, participant_code, started_utc desc);

alter table public.driving_sessions enable row level security;
revoke all on public.driving_sessions from anon, authenticated;
grant select, insert, update on public.driving_sessions to authenticated;

create policy "read_own_observations" on public.driving_sessions for select to authenticated
using (owner_id = (select auth.uid()));
create policy "insert_own_observations" on public.driving_sessions for insert to authenticated
with check (owner_id = (select auth.uid()));
create policy "update_own_observations" on public.driving_sessions for update to authenticated
using (owner_id = (select auth.uid())) with check (owner_id = (select auth.uid()));

comment on table public.driving_sessions is
'One final Unity observation document per session. Retry-safe UUID upsert. Research operator owns rows; participant_code identifies the observed driver. No anonymous access.';
commit;
