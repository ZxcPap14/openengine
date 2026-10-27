-- Gameplay rules, run hot and reloaded without a restart (design.md §8.2).
-- Reads:  snapshot.rules — events (touch count), k<i>/e<i> (sensor kind and handle), fell, score, health, phase
-- Writes: api.coin_fx, api.add_score, api.remove_sensor, api.hurt, api.checkpoint, api.finish
-- Sensor kinds: 0 coin, 1 hazard, 2 finish, 3 checkpoint.

local COIN, HAZARD, FINISH, CHECKPOINT = 0, 1, 2, 3

-- Edit this while the game runs: the next coin is worth the new value, no restart.
local COIN_VALUE = 1

function on_rules(dt, t)
    local rules = snapshot.rules
    for i = 1, rules.events do
        local kind = rules['k' .. i]
        local sensor = rules['e' .. i]
        if kind == COIN then
            api.coin_fx(sensor)
            api.add_score(COIN_VALUE)
            api.remove_sensor(sensor)
        elseif kind == HAZARD then
            api.hurt()
        elseif kind == FINISH then
            api.finish()
        elseif kind == CHECKPOINT then
            api.checkpoint(sensor)
        end
    end

    if rules.fell == 1 then
        api.hurt()
    end
end
