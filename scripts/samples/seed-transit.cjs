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

function seedTransit({ app, database, output }) {
    assert.match(database, /^FareLang(?:Sample|123)_[a-f0-9]{32}$/);
    const sql = localSql(database, output);
    assert.equal(sql('SELECT COUNT(*) FROM farelang.Routes'), '0', 'Expected a fresh test database');
    const pilot = fs.readFileSync(path.join(app, 'Data/PilotMap.json'), 'utf8').replaceAll("'", "''");
    sql("DECLARE @map nvarchar(max)=N'" + pilot + "';\n" + [
        "SELECT t.routeId,t.tripId,CONVERT(int,j.[key])+1 seq,s.id,s.name,s.lat,s.lng INTO #visits",
        "FROM OPENJSON(@map,'$.trips') WITH(routeId nvarchar(200),tripId nvarchar(200),stops nvarchar(max) AS JSON) t",
        "CROSS APPLY OPENJSON(t.stops) j CROSS APPLY OPENJSON(j.value) WITH(id nvarchar(200),name nvarchar(max),lat float,lng float) s;",
        "INSERT farelang.Routes(route_id,route_long_name) SELECT DISTINCT routeId,'Pilot' FROM #visits;",
        "INSERT farelang.Trips(trip_id,route_id) SELECT DISTINCT tripId,routeId FROM #visits;",
        "INSERT farelang.Stops(stop_id,stop_name,stop_lat,stop_lon) SELECT DISTINCT id,name,lat,lng FROM #visits;",
        "INSERT farelang.StopTimes(trip_id,stop_sequence,stop_id) SELECT tripId,seq,id FROM #visits;",
    ].join('\n'));
    if (database.startsWith('FareLangSample_')) {
        const seed = fs.readFileSync(path.join(__dirname, 'transit.sql'), 'utf8');
        sql(seed.replace('__SAMPLE_DATABASE__', database));
        const counts = sql(`SELECT (SELECT COUNT(*) FROM farelang.Routes),
            (SELECT COUNT(*) FROM farelang.Trips), (SELECT COUNT(*) FROM farelang.Stops),
            (SELECT COUNT(*) FROM farelang.StopTimes), (SELECT COUNT(*) FROM farelang.reviewed_route_stops),
            (SELECT COUNT(*) FROM farelang.TripServiceReviews), (SELECT COUNT(*) FROM farelang.TripDistanceReadings)`);
        assert.equal(counts, '6|6|28|38|38|0|0');
        console.log('Sample only. Routes, trips, stops, visits, exposed visits, service and distance reviews:', counts);
    }
}

module.exports = { instance, localSql, seedTransit };
