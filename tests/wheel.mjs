import assert from 'node:assert/strict'
import {readStep} from '../web/wheel.mjs'
const group=rows=>rows.reduce(readStep,null)
assert.equal(group([0,NaN]),null)
assert.deepEqual(group([100,30,-8]),{dir:1,count:3,reversed:true})
assert.deepEqual(group([-.125,-2]),{dir:-1,count:2,reversed:false})
assert.equal(group([1,-1,1]).reversed,true)
console.log('Wheel grouping PASS')
