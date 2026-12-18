// LocalDB only. Both test runners create a unique database before calling this helper.
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');

const instance = '(localdb)\\MSSQLLocalDB';

function localSql(database, output) {
    return function sql(query, target = database) {
        const file = path.join(output, 'check.sql');
        fs.writeFileSync(file, 'SET NOCOUNT ON;\n' + query);
        // Allow a slow LocalDB login without retrying a batch that may contain writes.
        return execFileSync('sqlcmd', ['-S', instance, '-E', '-l', '60', '-d', target, '-b', '-x', '-I', '-W', '-h', '-1',
            '-s', '|', '-f', '65001', '-i', file], { encoding: 'utf8', windowsHide: true }).trim();
    };
}

// Coverage files omit database keys. Preserve the two pilot fingerprints and
// assign local IDs to other stops, sharing a key at every repeat visit.
function coverageSample(app, pilot) {
    const key = s => JSON.stringify([s.name, s.lat, s.lng]);
    const ids = new Map(pilot.trips.flatMap(t => t.stops.map(s => [key(s), s.id])));
    const trips = [];
    for (let i = 1; i <= 6; i++) {
        const file = path.join(app, 'wwwroot/coverage', 'osm-20261206-' + i + '.json');
        for (const {id, visits} of JSON.parse(fs.readFileSync(file, 'utf8')).trips) {
            const stops = visits.map(s => {
                const k = key(s);
                if (!ids.has(k)) ids.set(k, 'SAMPLE_' + ids.size);
                return { id:ids.get(k), name:s.name, lat:s.lat, lng:s.lng, metres:s.metres };
            });
            trips.push({routeId:'MJ_OSM_' + id, tripId:'MJ_TR_' + id, stops});
        }
    }
    assert.equal(trips.length, 65);
    assert.equal(ids.size, 1152);
    assert.equal(trips.reduce((sum, t) => sum + t.stops.length, 0), 1642);
    return {trips};
}

function seedTransit({ app, database, output }) {
    assert.match(database, /^FareLang(?:FullSample|Sample|123)_[a-f0-9]{32}$/);
    const sql = localSql(database, output);
    assert.equal(sql('SELECT COUNT(*) FROM farelang.Routes'), '0', 'Expected a fresh test database');
    const full = database.startsWith('FareLangFullSample_');
    const pilot = JSON.parse(fs.readFileSync(path.join(app, 'Data/PilotMap.json'), 'utf8'));
    const payload = JSON.stringify(full ? coverageSample(app, pilot) : pilot, null, 1).replaceAll("'", "''");
    const inserts = [
        "SELECT t.routeId,t.tripId,CONVERT(int,j.[key])+1 seq,s.id,s.name,s.lat,s.lng,s.metres INTO #visits",
        "FROM OPENJSON(@map,'$.trips') WITH(routeId nvarchar(200),tripId nvarchar(200),stops nvarchar(max) AS JSON) t",
        "CROSS APPLY OPENJSON(t.stops) j CROSS APPLY OPENJSON(j.value) WITH(id nvarchar(200),name nvarchar(max),lat float,lng float,metres int) s;",
        "INSERT farelang.Routes(route_id,route_long_name) SELECT DISTINCT routeId,CASE WHEN routeId IN ('MJ_OSM_9279677','MJ_OSM_9279638') THEN 'Pilot' ELSE 'Sample' END FROM #visits;",
        "INSERT farelang.Trips(trip_id,route_id) SELECT DISTINCT tripId,routeId FROM #visits;",
        "INSERT farelang.Stops(stop_id,stop_name,stop_lat,stop_lon) SELECT DISTINCT id,name,lat,lng FROM #visits;",
        "INSERT farelang.StopTimes(trip_id,stop_sequence,stop_id) SELECT tripId,seq,id FROM #visits;",
    ].join('\n');
    const extra = full ? fs.readFileSync(path.join(__dirname, 'coverage.sql'), 'utf8')
        .replace('__SAMPLE_DATABASE__', database) : '';
    sql("SET XACT_ABORT ON; BEGIN TRANSACTION;\nDECLARE @map nvarchar(max)=N'" + payload + "';\n" +
        inserts + '\n' + extra + '\nCOMMIT;');
    const small = database.startsWith('FareLangSample_');
    if (small) {
        const seed = fs.readFileSync(path.join(__dirname, 'transit.sql'), 'utf8');
        sql(seed.replace('__SAMPLE_DATABASE__', database));
    }
    const counts = sql(`SELECT (SELECT COUNT(*) FROM farelang.Routes),
        (SELECT COUNT(*) FROM farelang.Trips), (SELECT COUNT(*) FROM farelang.Stops),
        (SELECT COUNT(*) FROM farelang.StopTimes), (SELECT COUNT(*) FROM farelang.reviewed_route_stops),
        (SELECT COUNT(*) FROM farelang.TripServiceReviews), (SELECT COUNT(*) FROM farelang.TripDistanceReadings)`);
    const expected = full ? '65|65|1152|1642|64|0|0' : small ? '6|6|28|38|38|0|0' : '2|2|25|26|26|0|0';
    assert.equal(counts, expected);
    console.log('Test routes, trips, stops, visits, exposed visits, service and distance reviews:', counts);
}

module.exports = { instance, localSql, seedTransit };
